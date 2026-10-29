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
