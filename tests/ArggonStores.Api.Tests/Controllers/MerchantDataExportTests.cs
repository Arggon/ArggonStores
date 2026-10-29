using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Export;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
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

    private readonly PostgreSqlDatabaseFixture<MerchantDataExportTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private readonly IntegrationTestFactory _billingFactory;

    public MerchantDataExportTests(PostgreSqlDatabaseFixture<MerchantDataExportTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString);
        _billingFactory = new IntegrationTestFactory(fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["Billing:SubscriptionsEnabled"] = "true",
        });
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

        await ctx.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _billingFactory.DisposeAsync();
    }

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

    private static void SetStatus(StoreSubscription sub, SubscriptionStatus status)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Status), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, status);
    }

    private static void SetCancelReason(StoreSubscription sub, string reason)
    {
        var prop = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelReason), BindingFlags.Instance | BindingFlags.Public)!;
        prop.SetValue(sub, reason);
        var cancelledAt = typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.CancelledAt), BindingFlags.Instance | BindingFlags.Public)!;
        cancelledAt.SetValue(sub, DateTime.UtcNow);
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
}
