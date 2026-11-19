using System.IdentityModel.Tokens.Jwt;
using Npgsql;
using Moq;
using Microsoft.Extensions.Logging;
using ArggonStores.Shared.Retention;
using ArggonStores.Application.Retention;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Export;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Export;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class MerchantDataExportTests : IClassFixture<PostgreSqlDatabaseFixture<MerchantDataExportTests>>, IAsyncLifetime
{
    private static readonly Guid StoreA = Guid.Parse("10020000-0000-4000-8000-0000000000a1");
    private static readonly Guid StoreB = Guid.Parse("10020000-0000-4000-8000-0000000000b1");
    private static readonly Guid ManagerA = Guid.Parse("10020000-0000-4000-8000-0000000000a2");
    private static readonly Guid CashierA = Guid.Parse("10020000-0000-4000-8000-0000000000a3");
    private static readonly Guid ManagerB = Guid.Parse("10020000-0000-4000-8000-0000000000b2");
    private static readonly Guid CategoryA = Guid.Parse("10020000-0000-4000-8000-0000000000c1");
    private static readonly Guid ProductA = Guid.Parse("10020000-0000-4000-8000-0000000000e1");
    private static readonly Guid ProductB = Guid.Parse("10020000-0000-4000-8000-0000000000e2");
    private static readonly Guid CustomerA = Guid.Parse("10020000-0000-4000-8000-0000000000d1");
    private static readonly Guid CustomerB = Guid.Parse("10020000-0000-4000-8000-0000000000d2");
    private static readonly Guid OrderA = Guid.Parse("10020000-0000-4000-8000-0000000000aa");
    private static readonly Guid OrderB = Guid.Parse("10020000-0000-4000-8000-0000000000bb");
    private static readonly Guid OrderItemA = Guid.Parse("10020000-0000-4000-8000-0000000000a4");
    private static readonly Guid OrderItemB = Guid.Parse("10020000-0000-4000-8000-0000000000b4");
    private static readonly Guid MovementA = Guid.Parse("10020000-0000-4000-8000-0000000000a5");
    private static readonly Guid MovementB = Guid.Parse("10020000-0000-4000-8000-0000000000b5");
    private static readonly Guid ShiftA = Guid.Parse("10020000-0000-4000-8000-0000000000a6");
    private static readonly Guid ShiftB = Guid.Parse("10020000-0000-4000-8000-0000000000b6");
    private static readonly Guid TxA = Guid.Parse("10020000-0000-4000-8000-0000000000a7");
    private static readonly Guid SaleA = Guid.Parse("10020000-0000-4000-8000-0000000000a8");
    private static readonly Guid SaleItemA = Guid.Parse("10020000-0000-4000-8000-0000000000a9");
    private static readonly Guid SaleB = Guid.Parse("10020000-0000-4000-8000-0000000000b8");
    private static readonly Guid SaleItemB = Guid.Parse("10020000-0000-4000-8000-0000000000b9");
    private static readonly Guid PayA = Guid.Parse("10020000-0000-4000-8000-0000000000c7");
    private static readonly Guid PayB = Guid.Parse("10020000-0000-4000-8000-0000000000c8");
    private static readonly Guid NullStoreMovement = Guid.Parse("10020000-0000-4000-8000-0000000000c9");
    private static readonly Guid OrderC = Guid.Parse("10020000-0000-4000-8000-0000000000ca");
    private static readonly Guid OrderItemC = Guid.Parse("10020000-0000-4000-8000-0000000000cb");
    private static readonly Guid OrderD = Guid.Parse("10020000-0000-4000-8000-0000000000cd");
    private static readonly Guid OrderItemD = Guid.Parse("10020000-0000-4000-8000-0000000000ce");

    private readonly PostgreSqlDatabaseFixture<MerchantDataExportTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private readonly IntegrationTestFactory _billingFactory;

    public MerchantDataExportTests(PostgreSqlDatabaseFixture<MerchantDataExportTests> fixture)
    {
        _fixture = fixture;
        _factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
        _billingFactory = _fixture.GetOrCreateFactory("billing", () => new IntegrationTestFactory(fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["Billing:SubscriptionsEnabled"] = "true",
        }));
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreA, "Export Store A", "Addr A", "export-a")
            .WithStore(StoreB, "Export Store B", "Addr B", "export-b")
            .WithUser(ManagerA, "mgrA1002", "Test123!", "Manager A", UserRole.Manager, StoreA)
            .WithUser(CashierA, "cashA1002", "Test123!", "Cashier A", UserRole.Cashier, StoreA)
            .WithUser(ManagerB, "mgrB1002", "Test123!", "Manager B", UserRole.Manager, StoreB)
            .WithCategory(CategoryA, "Cat A", ownerStoreId: StoreA)
            .WithProduct(ProductA, "1002000000001", "SecretA-Only", UnitType.Unit, 0.21m, CategoryA, ownerStoreId: StoreA)
            .WithProduct(ProductB, "1002000000002", "SecretB-Only", UnitType.Unit, 0.21m, CategoryA, ownerStoreId: StoreB)
            .WithStoreProduct(StoreA, ProductA)
            .WithStoreProduct(StoreB, ProductB)
            .WithPrice(StoreA, ProductA, 100m)
            .WithPrice(StoreB, ProductB, 200m)
            .SaveAsync(_fixture.ConnectionString);

        await using var ctx = _fixture.CreateContext();
        ctx.StoreCustomers.Add(new StoreCustomer(CustomerA, StoreA, "Cliente A", "20111111111", "a@example.com", null, null));
        ctx.StoreCustomers.Add(new StoreCustomer(CustomerB, StoreB, "Cliente B", "20222222222", "b@example.com", null, null));

        var settingsA = new StoreSettings(Guid.Parse("10020000-0000-4000-8000-0000000000f1"), StoreA);
        var settingsB = new StoreSettings(Guid.Parse("10020000-0000-4000-8000-0000000000f2"), StoreB);
        ctx.StoreSettings.Add(settingsA);
        ctx.StoreSettings.Add(settingsB);

        // Plant an encrypted-looking MP secret that must never appear in the export body.
        var settings = settingsA;
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: "ENCRYPTED_MP_ACCESS_TOKEN_SECRET",
            publicKey: "APP_USR-public",
            webhookSecretEncrypted: "ENCRYPTED_MP_WEBHOOK_SECRET",
            mode: "sandbox",
            collectorId: "123",
            userId: "456",
            refreshTokenEncrypted: "ENCRYPTED_MP_REFRESH_SECRET",
            authorizedAt: DateTime.UtcNow,
            sellerEmail: "seller-a@example.com");

        // ResetDatabaseAsync truncates SubscriptionPlans; re-seed B0 for FK + CanExport tests.
        var planNow = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ctx.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            utcNow: planNow));
        var subA = StoreSubscription.CreateTrial(StoreA, DateTime.UtcNow, SubscriptionPlan.SeedIds.B0);
        var subB = StoreSubscription.CreateTrial(StoreB, DateTime.UtcNow, SubscriptionPlan.SeedIds.B0);
        ctx.StoreSubscriptions.Add(subA);
        ctx.StoreSubscriptions.Add(subB);

        var now = DateTime.UtcNow;
        var orderA = new EcommerceOrder(
            OrderA, StoreA, Guid.Parse("10020000-0000-4000-8000-0000000000c5"),
            "token-a-not-exported", "Cliente A", "a@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            100m, 21m, 121m, now.AddMinutes(-30),
            EcommerceOrderStatus.Paid, PaymentStatus.Paid, now.AddMinutes(-25), now.AddMinutes(-25))
        {
            Items =
            [
                new EcommerceOrderItem(OrderItemA, ProductA, "SecretA-Only", "1002000000001", 100m, 1m, 0.21m, 100m, 21m, 121m)
            ]
        };
        var orderB = new EcommerceOrder(
            OrderB, StoreB, Guid.Parse("10020000-0000-4000-8000-0000000000c6"),
            "token-b-not-exported", "Cliente B", "b@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            200m, 42m, 242m, now.AddMinutes(-20),
            EcommerceOrderStatus.Paid, PaymentStatus.Paid, now.AddMinutes(-15), now.AddMinutes(-15))
        {
            Items =
            [
                new EcommerceOrderItem(OrderItemB, ProductB, "SecretB-Only", "1002000000002", 200m, 1m, 0.21m, 200m, 42m, 242m)
            ]
        };
        ctx.EcommerceOrders.Add(orderA);
        ctx.EcommerceOrders.Add(orderB);

        ctx.StockMovements.Add(new StockMovement
        {
            Id = MovementA,
            ProductId = ProductA,
            StoreId = StoreA,
            Quantity = 1m,
            Type = MovementType.Outbound,
            CreatedAt = now.AddMinutes(-25),
            UserId = ManagerA,
            Notes = "mov-A-only",
            EcommerceOrderId = OrderA,
            Reason = StockMovementReason.Unspecified,
        });
        ctx.StockMovements.Add(new StockMovement
        {
            Id = MovementB,
            ProductId = ProductB,
            StoreId = StoreB,
            Quantity = 2m,
            Type = MovementType.Outbound,
            CreatedAt = now.AddMinutes(-15),
            UserId = ManagerB,
            Notes = "mov-B-only",
            EcommerceOrderId = OrderB,
            Reason = StockMovementReason.Unspecified,
        });

        ctx.CashShifts.Add(new CashShift
        {
            Id = ShiftA,
            StoreId = StoreA,
            CashierId = CashierA,
            OpenedAt = now.AddHours(-2),
            OpeningBalance = 500m,
            ExpectedBalance = 500m,
            Status = CashShiftStatus.Open,
            ReconciliationStatus = CashReconciliationStatus.Pending,
            Notes = "shift-A-only",
        });
        ctx.CashShifts.Add(new CashShift
        {
            Id = ShiftB,
            StoreId = StoreB,
            CashierId = ManagerB,
            OpenedAt = now.AddHours(-1),
            OpeningBalance = 800m,
            ExpectedBalance = 800m,
            Status = CashShiftStatus.Open,
            ReconciliationStatus = CashReconciliationStatus.Pending,
            Notes = "shift-B-only",
        });
        ctx.CashTransactions.Add(new CashTransaction
        {
            Id = TxA,
            CashShiftId = ShiftA,
            Type = CashTransactionType.Opening,
            Amount = 500m,
            Notes = "tx-A-only",
            CreatedAt = now.AddHours(-2),
        });

        var saleA = new Sale(
            SaleA, Guid.Parse("10020000-0000-4000-8000-0000000000d8"), StoreA,
            "R-A-1002", CashierA, "Cashier A", 100m, 21m, 121m, 121m, 0m,
            SaleStatus.Completed, now.AddMinutes(-10), "pos", PaymentMethod.Cash)
        {
            Items =
            [
                new SaleItem(SaleItemA, SaleA, ProductA, "SecretA-Only", "1002000000001", 100m, 1m, 0.21m, lineTotal: 100m)
            ]
        };
        var saleB = new Sale(
            SaleB, Guid.Parse("10020000-0000-4000-8000-0000000000d9"), StoreB,
            "R-B-1002", ManagerB, "Manager B", 200m, 42m, 242m, 242m, 0m,
            SaleStatus.Completed, now.AddMinutes(-5), "pos", PaymentMethod.Cash)
        {
            Items =
            [
                new SaleItem(SaleItemB, SaleB, ProductB, "SecretB-Only", "1002000000002", 200m, 1m, 0.21m, lineTotal: 200m)
            ]
        };
        ctx.Sales.Add(saleA);
        ctx.Sales.Add(saleB);

        ctx.PaymentTransactions.Add(new PaymentTransaction(PayA, StoreA, OrderA, "MercadoPago", 121m, PaymentStatus.Paid, now.AddMinutes(-25), providerReference: "pref-A", providerInitPoint: "https://mp.example/checkout?token=SECRET_INIT_POINT_A", completedAt: now.AddMinutes(-25)));
        ctx.PaymentTransactions.Add(new PaymentTransaction(PayB, StoreB, OrderB, "MercadoPago", 242m, PaymentStatus.Paid, now.AddMinutes(-15), providerReference: "pref-B", providerInitPoint: "https://mp.example/checkout?token=SECRET_INIT_POINT_B", completedAt: now.AddMinutes(-15)));

        ctx.StockMovements.Add(new StockMovement
        {
            Id = NullStoreMovement,
            ProductId = ProductA,
            StoreId = null,
            Quantity = 9m,
            Type = MovementType.Outbound,
            CreatedAt = now.AddMinutes(-1),
            UserId = ManagerA,
            Notes = "null-store-must-exclude",
            Reason = StockMovementReason.Unspecified,
        });

        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Export_AsManager_ReturnsJsonScopedToCallerStore_AndOmitsSecrets()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));

        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("ENCRYPTED_MP_ACCESS_TOKEN_SECRET", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ENCRYPTED_MP_WEBHOOK_SECRET", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ENCRYPTED_MP_REFRESH_SECRET", body, StringComparison.Ordinal);
        Assert.DoesNotContain("PasswordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("orderToken", body, StringComparison.OrdinalIgnoreCase);

        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(StoreA, doc.StoreId);
        Assert.Contains(doc.Catalog, c => c.Name == "SecretA-Only");
        Assert.DoesNotContain(doc.Catalog, c => c.Name == "SecretB-Only");
        Assert.Contains(doc.Customers, c => c.FullName == "Cliente A");
        Assert.DoesNotContain(doc.Customers, c => c.FullName == "Cliente B");
        Assert.True(doc.Config.MercadoPagoConfigured);
        Assert.Equal("seller-a@example.com", doc.Config.MercadoPagoSellerEmail);
        Assert.Contains(doc.OrderItems, i => i.Id == OrderItemA && i.ProductName == "SecretA-Only");
        Assert.DoesNotContain(doc.OrderItems, i => i.Id == OrderItemB);
        Assert.Contains(doc.StockMovements, m => m.Id == MovementA && m.Notes == "mov-A-only");
        Assert.DoesNotContain(doc.StockMovements, m => m.Id == MovementB);
        Assert.Contains(doc.CashShifts, s => s.Id == ShiftA && s.Notes == "shift-A-only");
        Assert.DoesNotContain(doc.CashShifts, s => s.Id == ShiftB);
        Assert.Contains(doc.CashShifts.SelectMany(s => s.Transactions), tx => tx.Id == TxA);
        Assert.Contains(doc.SaleItems, i => i.Id == SaleItemA && i.ProductName == "SecretA-Only");
        Assert.DoesNotContain(doc.SaleItems, i => i.Id == SaleItemB);
        Assert.Contains(doc.PaymentTransactions, t => t.Id == PayA && t.OrderId == OrderA);
        Assert.DoesNotContain(doc.PaymentTransactions, t => t.Id == PayB);
        Assert.DoesNotContain(doc.StockMovements, m => m.Id == NullStoreMovement);
        Assert.DoesNotContain(doc.StockMovements, m => m.Notes == "null-store-must-exclude");
        Assert.DoesNotContain("SECRET_INIT_POINT", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ProviderInitPoint", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("RawPayload", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(doc.Sections, s => s.Name == "orderItems");
        Assert.DoesNotContain("token-a-not-exported", body, StringComparison.Ordinal);
        Assert.DoesNotContain("token-b-not-exported", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_Csv_NeutralizesFormulaInjectionInCells()
    {
        await using (var ctx = _fixture.CreateContext())
        {
            ctx.StoreCustomers.Add(new StoreCustomer(
                Guid.Parse("10020000-0000-4000-8000-0000000000d3"),
                StoreA,
                "=1+2",
                null, null, null, null));
            await ctx.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=csv");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("'=1+2", csv, StringComparison.Ordinal);
        Assert.Contains("# orderItems", csv, StringComparison.Ordinal);
        Assert.Contains("# stockMovements", csv, StringComparison.Ordinal);
        Assert.Contains("# cashShifts", csv, StringComparison.Ordinal);
        Assert.Contains("SecretA-Only", csv, StringComparison.Ordinal);
        Assert.Contains("mov-A-only", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretB-Only", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("mov-B-only", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("token-a-not-exported", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_Json_IncludesOrderLineItemsForCallerStoreOnly()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(
            await response.Content.ReadAsStringAsync(),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Single(doc.OrderItems);
        Assert.Equal(OrderItemA, doc.OrderItems[0].Id);
        Assert.Equal(OrderA, doc.OrderItems[0].OrderId);
        Assert.Equal("SecretA-Only", doc.OrderItems[0].ProductName);
        Assert.Equal(121m, doc.OrderItems[0].LineTotal);
    }

    [Fact]
    public async Task Export_AsCashier_Returns403()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, CashierA, "Cashier"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Export_Anonymous_Returns401()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Export_ManagerOfOtherStore_CannotSeeStoreAData()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreB, ManagerB, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SecretA-Only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Cliente A", body, StringComparison.Ordinal);
        Assert.Contains("SecretB-Only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("mov-A-only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("shift-A-only", body, StringComparison.Ordinal);
        Assert.DoesNotContain(OrderItemA.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mov-B-only", body, StringComparison.Ordinal);
        Assert.Contains("shift-B-only", body, StringComparison.Ordinal);

        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(
            body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Contains(doc.OrderItems, i => i.Id == OrderItemB);
        Assert.DoesNotContain(doc.OrderItems, i => i.Id == OrderItemA);
        Assert.Contains(doc.StockMovements, m => m.Id == MovementB);
        Assert.DoesNotContain(doc.StockMovements, m => m.Id == MovementA);
        Assert.Contains(doc.CashShifts, s => s.Id == ShiftB);
        Assert.DoesNotContain(doc.CashShifts, s => s.Id == ShiftA);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Trial)]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.ReadOnly)]
    [InlineData(SubscriptionStatus.Suspended)]
    [InlineData(SubscriptionStatus.Cancelled)]
    public async Task Export_WithSubscriptionsEnabled_SucceedsForEveryAccountState(SubscriptionStatus status)
    {
        await using (var ctx = _fixture.CreateContext())
        {
            var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreA);
            SetStatus(sub, status);
            if (status == SubscriptionStatus.Cancelled)
                SetCancelReason(sub, SubscriptionCancelReasons.Baja);
            await ctx.SaveChangesAsync();
        }

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(
            await response.Content.ReadAsStringAsync(),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(StoreA, doc.StoreId);
        Assert.Equal(status.ToString(), doc.Subscription?.Status);
    }

    [Fact]
    public async Task Export_WithSubscriptionsEnabled_Succeeds_On_BillingOnly()
    {
        // Restricted AwaitingPaymentMethod + BillingOnly still allows CanExport (#1023 + #973 S2).
        await using (var ctx = _fixture.CreateContext())
        {
            var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreA);
            SetStatus(sub, SubscriptionStatus.AwaitingPaymentMethod);
            SetAccessMode(sub, SubscriptionAccessMode.BillingOnly);
            SetGraceStartedAt(sub, DateTime.UtcNow);
            await ctx.SaveChangesAsync();
        }

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Export_WhenSuspendedWithSuspendedSince_SetsExportCompletedAt()
    {
        var suspendedAt = DateTime.UtcNow.AddDays(-10);
        await SuspendStoreViaGapClockAsync(StoreA, suspendedAt);

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var state = await LoadPurgeStateAsync(StoreA);
        Assert.NotNull(state);
        Assert.NotNull(state!.ExportCompletedAt);
        Assert.Equal(OperationalPurgeStatus.Pending, state.Status);
        Assert.Equal(StoreA, state.StoreId);
    }

    [Fact]
    public async Task Export_WhenMarkThrows42501_Returns200_AndDoesNotSetExportCompletedAt()
    {
        var suspendedAt = DateTime.UtcNow.AddDays(-10);
        await SuspendStoreViaGapClockAsync(StoreA, suspendedAt);

        var pg = new PostgresException(
            "permission denied for function purge_state_mark_export_completed",
            "ERROR",
            "ERROR",
            "42501");
        var (status, logs, measured) = await ExportWithThrowingMarkerAsync(pg);

        Assert.Equal(HttpStatusCode.OK, status);
        var state = await LoadPurgeStateAsync(StoreA);
        Assert.True(state is null || state.ExportCompletedAt is null);
        Assert.Contains(logs, m =>
            m.Contains(StoreA.ToString(), StringComparison.Ordinal)
            && m.Contains("42501", StringComparison.Ordinal)
            && m.Contains("Export completion mark failed", StringComparison.Ordinal)
            && !m.Contains("permission denied", StringComparison.Ordinal));
        Assert.True(measured >= 1, $"expected failed counter increment, got {measured}");
    }

    [Fact]
    public async Task Export_WhenMarkThrowsGenericException_Returns200_AndDoesNotSetExportCompletedAt()
    {
        var suspendedAt = DateTime.UtcNow.AddDays(-10);
        await SuspendStoreViaGapClockAsync(StoreA, suspendedAt);

        var (status, logs, measured) = await ExportWithThrowingMarkerAsync(
            new InvalidOperationException("boom-secret"));

        Assert.Equal(HttpStatusCode.OK, status);
        var state = await LoadPurgeStateAsync(StoreA);
        Assert.True(state is null || state.ExportCompletedAt is null);
        Assert.Contains(logs, m =>
            m.Contains(StoreA.ToString(), StringComparison.Ordinal)
            && m.Contains("Export completion mark failed", StringComparison.Ordinal)
            && !m.Contains("boom-secret", StringComparison.Ordinal));
        Assert.True(measured >= 1, $"expected failed counter increment, got {measured}");
    }

    [Fact]
    public async Task Export_WhenExportCompletedAtAlreadySet_KeepsFirstTimestamp()
    {
        var suspendedAt = DateTime.UtcNow.AddDays(-10);
        await SuspendStoreViaGapClockAsync(StoreA, suspendedAt);

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        var first = (await LoadPurgeStateAsync(StoreA))!.ExportCompletedAt;
        Assert.NotNull(first);

        await Task.Delay(20); // ensure wall clock can move

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        var second = (await LoadPurgeStateAsync(StoreA))!.ExportCompletedAt;
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Export_ManagerOfOtherStore_DoesNotSetCallerPeerExportCompletedAt()
    {
        var suspendedAt = DateTime.UtcNow.AddDays(-10);
        await SuspendStoreViaGapClockAsync(StoreA, suspendedAt);
        await SuspendStoreViaGapClockAsync(StoreB, suspendedAt);

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreB, ManagerB, "Manager"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);

        Assert.Null(await LoadPurgeStateAsync(StoreA));
        var stateB = await LoadPurgeStateAsync(StoreB);
        Assert.NotNull(stateB);
        Assert.NotNull(stateB!.ExportCompletedAt);
        Assert.Equal(StoreB, stateB.StoreId);
    }

    [Fact]
    public async Task Export_WhenActive_DoesNotCreatePurgeStateOrUnlockGate()
    {
        // Trial/Active has no SuspendedSince — hook must no-op so purge still refuses.
        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        Assert.Null(await LoadPurgeStateAsync(StoreA));
    }

    [Fact]
    public async Task Export_AfterReactivateAndResuspend_ClearsStaleExportUntilNewExport()
    {
        var episode1 = DateTime.UtcNow.AddDays(-40);
        var episode2 = DateTime.UtcNow.AddDays(-5);
        await SuspendStoreViaGapClockAsync(StoreA, episode1);

        using var client = _billingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);

        var afterFirst = await LoadPurgeStateAsync(StoreA);
        Assert.NotNull(afterFirst!.ExportCompletedAt);
        Assert.Equal(TruncateUtc(episode1), TruncateUtc(afterFirst.SuspendedAt));

        // Simulate reactivation that clears the gap clock, then a new suspension episode
        // via the PastDue path (Active → PastDue → ReadOnly → Suspended).
        await ReactivateClearingSuspendedSinceAsync(StoreA);
        Assert.NotNull((await LoadPurgeStateAsync(StoreA))!.ExportCompletedAt); // row untouched until export/re-arm
        await ResuspendFromActiveViaPastDueAsync(StoreA, episode2);

        // Stale export still on disk for episode1 — fail closed until a new export re-arms.
        var stale = await LoadPurgeStateAsync(StoreA);
        Assert.NotNull(stale!.ExportCompletedAt);
        Assert.Equal(TruncateUtc(episode1), TruncateUtc(stale.SuspendedAt));
        Assert.False(stale.IsSameEpisode(TruncateUtc(episode2)));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        var rearmed = await LoadPurgeStateAsync(StoreA);
        Assert.NotNull(rearmed!.ExportCompletedAt);
        Assert.Equal(TruncateUtc(episode2), TruncateUtc(rearmed.SuspendedAt));
        Assert.True(rearmed.IsSameEpisode(TruncateUtc(episode2)));
        Assert.Equal(OperationalPurgeStatus.Pending, rearmed.Status);
    }


    [Fact]
    public async Task Export_FormatBogus_Returns400()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=bogus");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Export_OmitsPaymentInitPointAndNullStoreStockMovements()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SECRET_INIT_POINT", body, StringComparison.Ordinal);
        Assert.DoesNotContain("null-store-must-exclude", body, StringComparison.Ordinal);
        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.All(doc.PaymentTransactions, t => Assert.Equal("ARS", t.Currency));
        Assert.Contains(doc.PaymentTransactions, t => t.ProviderOperationId == "pref-A" || t.Id == PayA);
    }

    [Fact]
    public async Task Export_WithTinyCap_SignalsTruncation_AndScopesChildrenToExportedParents()
    {
        await using (var ctx = _fixture.CreateContext())
        {
            var now = DateTime.UtcNow;
            ctx.EcommerceOrders.Add(new EcommerceOrder(
                OrderC, StoreA, Guid.Parse("10020000-0000-4000-8000-0000000000cc"),
                "token-c-not-exported", "Cliente C", "c@example.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                50m, 10.5m, 60.5m, now.AddMinutes(-5),
                EcommerceOrderStatus.Paid, PaymentStatus.Paid, now.AddMinutes(-4), now.AddMinutes(-4))
            {
                Items =
                [
                    new EcommerceOrderItem(OrderItemC, ProductA, "SecretA-Only", "1002000000001", 50m, 1m, 0.21m, 50m, 10.5m, 60.5m)
                ]
            });
            ctx.EcommerceOrders.Add(new EcommerceOrder(
                OrderD, StoreA, Guid.Parse("10020000-0000-4000-8000-0000000000cf"),
                "token-d-not-exported", "Cliente D", "d@example.com", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                40m, 8.4m, 48.4m, now.AddMinutes(-3),
                EcommerceOrderStatus.Paid, PaymentStatus.Paid, now.AddMinutes(-2), now.AddMinutes(-2))
            {
                Items =
                [
                    new EcommerceOrderItem(OrderItemD, ProductA, "SecretA-Only", "1002000000001", 40m, 1m, 0.21m, 40m, 8.4m, 48.4m)
                ]
            });
            await ctx.SaveChangesAsync();
        }

        using var tinyFactory = new IntegrationTestFactory(_fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["MerchantDataExport:MaxRowsPerSection"] = "2",
        }, services =>
        {
            services.PostConfigure<MerchantDataExportOptions>(o => o.MaxRowsPerSection = 2);
        });
        using var client = tinyFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(
            await response.Content.ReadAsStringAsync(),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        Assert.True(doc.Orders.Count <= 2);
        var ordersSection = Assert.Single(doc.Sections, s => s.Name == "orders");
        Assert.True(ordersSection.Truncated);
        Assert.Equal(doc.Orders.Count, ordersSection.RowCount);

        var exportedOrderIds = doc.Orders.Select(o => o.Id).ToHashSet();
        Assert.All(doc.OrderItems, i => Assert.Contains(i.OrderId, exportedOrderIds));
        Assert.DoesNotContain(doc.OrderItems, i => i.Id == OrderItemB);

        var csvResponse = await client.GetAsync("/api/export/merchant?format=csv");
        var csv = await csvResponse.Content.ReadAsStringAsync();
        Assert.Contains("# sections", csv, StringComparison.Ordinal);
        Assert.Contains("orders", csv, StringComparison.Ordinal);
        Assert.Contains("true", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WhenConcurrencyGateFull_Returns429WithRetryAfter()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var factory = new IntegrationTestFactory(_fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["MerchantDataExport:MaxConcurrentExports"] = "1",
            ["MerchantDataExport:ConcurrencyRetryAfterSeconds"] = "17",
        }, services =>
        {
            services.AddSingleton<IMerchantDataExportRepository>(new BlockingExportRepository(ready, release));
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));

        var first = client1.GetAsync("/api/export/merchant?format=json");
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var second = await client2.GetAsync("/api/export/merchant?format=json");
        Assert.Equal((HttpStatusCode)429, second.StatusCode);
        Assert.True(second.Headers.TryGetValues("Retry-After", out var retryValues));
        Assert.Equal("17", retryValues.First());
        release.TrySetResult();
        var firstResponse = await first;
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
    }

    private static DateTime TruncateUtc(DateTime value)
    {
        var utc = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        // timestamptz stores microseconds; wall-clock DateTime has 100ns ticks.
        return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMicrosecond), DateTimeKind.Utc);
    }

    private static void SetStatus(StoreSubscription sub, SubscriptionStatus status)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Status), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, status);
    }

    private static void SetAccessMode(StoreSubscription sub, SubscriptionAccessMode? mode)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.AccessMode), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, mode);
    }

    private static void SetGraceStartedAt(StoreSubscription sub, DateTime when)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.GraceStartedAt), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, when);
    }

    private static void SetCancelReason(StoreSubscription sub, string reason)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelReason), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, reason);
        var cancelledAt = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelledAt), BindingFlags.Instance | BindingFlags.Public)!;
        cancelledAt.SetValue(sub, DateTime.UtcNow);
    }

    private async Task SuspendStoreViaGapClockAsync(Guid storeId, DateTime suspendedAt)
    {
        await using var ctx = _fixture.CreateContext();
        var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == storeId);
        var e1 = sub.EnterAwaitingPaymentMethodEndOfTrial(suspendedAt.AddDays(-14));
        var e2 = sub.EnterReadOnly(suspendedAt.AddDays(-7));
        var e3 = sub.EnterSuspended(suspendedAt);
        ctx.StoreSubscriptionEvents.Add(e1);
        ctx.StoreSubscriptionEvents.Add(e2);
        ctx.StoreSubscriptionEvents.Add(e3);
        await ctx.SaveChangesAsync();
    }


    private async Task ReactivateClearingSuspendedSinceAsync(Guid storeId)
    {
        await using var ctx = _fixture.CreateContext();
        var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == storeId);
        // Reactivation path for Suspended is not fully wired yet; clear the sticky clock
        // the way a correct resubscribe must (Reviewer M2 / #1140).
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Status), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, SubscriptionStatus.Active);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.SuspendedSince), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.ReadOnlySince), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.GraceStartedAt), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.AccessMode), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.GraceKind), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelledAt), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelReason), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(sub, null);
        await ctx.SaveChangesAsync();
    }

    private async Task ResuspendFromActiveViaPastDueAsync(Guid storeId, DateTime suspendedAt)
    {
        await using var ctx = _fixture.CreateContext();
        var sub = await ctx.StoreSubscriptions.SingleAsync(s => s.StoreId == storeId);
        if (sub.Status != SubscriptionStatus.Active)
            throw new InvalidOperationException($"Expected Active, got {sub.Status}.");
        var e1 = sub.EnterPastDue(suspendedAt.AddDays(-14), suspendedAt.AddDays(-14));
        var e2 = sub.EnterReadOnly(suspendedAt.AddDays(-7));
        var e3 = sub.EnterSuspended(suspendedAt);
        ctx.StoreSubscriptionEvents.Add(e1);
        ctx.StoreSubscriptionEvents.Add(e2);
        ctx.StoreSubscriptionEvents.Add(e3);
        await ctx.SaveChangesAsync();
    }

    private async Task<StoreOperationalPurgeState?> LoadPurgeStateAsync(Guid storeId)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "test-read-purge-state"))
        {
            return await ctx.StoreOperationalPurgeStates
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.StoreId == storeId);
        }
    }

    [Fact]
    public async Task Export_IncludesReceptorProfileFields_FormatVersion4()
    {
        var updated = new DateTime(2026, 11, 10, 3, 0, 0, DateTimeKind.Utc);
        await using (var ctx = _fixture.CreateContext())
        {
            var store = await ctx.Stores.SingleAsync(s => s.Id == StoreA);
            store.SetReceptorProfile("Monotributo", 91, 80, "20123456786", "Kiosco Export SA", updated);
            await ctx.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));

        var jsonResponse = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, jsonResponse.StatusCode);
        var doc = JsonSerializer.Deserialize<MerchantDataExportDocument>(
            await jsonResponse.Content.ReadAsStringAsync(),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal("4", doc.FormatVersion);
        Assert.Equal("Monotributo", doc.Store.ReceptorConditionKey);
        Assert.Equal(91, doc.Store.ReceptorCondicionIvaId);
        Assert.Equal(80, doc.Store.ReceptorDocTipo);
        Assert.Equal("20123456786", doc.Store.ReceptorDocNro);
        Assert.Equal("Kiosco Export SA", doc.Store.ReceptorName);
        Assert.Equal(1, doc.Store.ReceptorProfileVersion);
        Assert.Equal(updated, doc.Store.ReceptorUpdatedAt);

        var csvResponse = await client.GetAsync("/api/export/merchant?format=csv");
        Assert.Equal(HttpStatusCode.OK, csvResponse.StatusCode);
        var csv = await csvResponse.Content.ReadAsStringAsync();
        Assert.Contains("receptorConditionKey", csv, StringComparison.Ordinal);
        Assert.Contains("receptorDocNro", csv, StringComparison.Ordinal);
        Assert.Contains("20123456786", csv, StringComparison.Ordinal);
        Assert.Contains("Kiosco Export SA", csv, StringComparison.Ordinal);
        Assert.Contains("Monotributo", csv, StringComparison.Ordinal);
    }

    private async Task<(HttpStatusCode Status, List<string> ErrorLogs, long Measured)> ExportWithThrowingMarkerAsync(
        Exception thrown)
    {
        var logs = new ListLoggerProvider();
        var measured = 0L;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ExportMarkMeters.Name
                && instrument.Name == ExportMarkMetrics.FailedCounterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) =>
        {
            Interlocked.Add(ref measured, measurement);
        });
        listener.Start();

        using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
            },
            services =>
            {
                services.AddLogging(b => b.AddProvider(logs));
                foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IOperationalPurgeRepository)).ToList())
                    services.Remove(descriptor);

                var mock = new Mock<IOperationalPurgeRepository>(MockBehavior.Loose);
                mock.Setup(p => p.MarkExportCompletedAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<DateTime>(),
                        It.IsAny<DateTime>(),
                        It.IsAny<string>(),
                        It.IsAny<string>(),
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()))
                    .ThrowsAsync(thrown);
                services.AddScoped(_ => mock.Object);
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Token(StoreA, ManagerA, "Manager"));
        var response = await client.GetAsync("/api/export/merchant?format=json");
        return (response.StatusCode, logs.Errors.ToList(), measured);
    }

    private sealed class ListLoggerProvider : ILoggerProvider
    {
        public List<string> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(ListLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel < LogLevel.Error)
                    return;
                if (!category.Contains("MerchantDataExportService", StringComparison.Ordinal))
                    return;
                lock (owner.Errors)
                    owner.Errors.Add(formatter(state, exception));
            }
        }
    }

    private static string Token(Guid storeId, Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString()),
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
    private sealed class BlockingExportRepository : IMerchantDataExportRepository
    {
        private readonly TaskCompletionSource _ready;
        private readonly TaskCompletionSource _release;

        public BlockingExportRepository(TaskCompletionSource ready, TaskCompletionSource release)
        {
            _ready = ready;
            _release = release;
        }

        public async Task<MerchantDataExportDocument?> BuildAsync(
            Guid storeId,
            DateTime exportedAtUtc,
            CancellationToken cancellationToken = default)
        {
            _ready.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new MerchantDataExportDocument
            {
                ExportedAtUtc = exportedAtUtc,
                StoreId = storeId,
                Store = new MerchantStoreExportRow
                {
                    Id = storeId,
                    Name = "blocked",
                    Address = "x",
                    Subdomain = "blocked",
                    CreatedAt = DateTime.UnixEpoch,
                    UpdatedAt = DateTime.UnixEpoch,
                },
            };
        }
    }
}
