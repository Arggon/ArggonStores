using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// #926: GET /api/stores/subdomain/{subdomain} must not return another tenant's fiscal
/// fields, and must not reveal whether a subdomain exists / is inactive / is billing-
/// suspended (uniform 404). Own-store staff still get full <see cref="StoreDto"/>;
/// anonymous public reads stay on GET /api/public/stores/{subdomain}.
/// </summary>
public class StoresControllerSubdomainFiscalTests
    : IClassFixture<PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("a1111111-1111-1111-1111-111111111111");
    private static readonly Guid StoreBId = Guid.Parse("b2222222-2222-2222-2222-222222222222");
    private static readonly Guid StoreInactiveId = Guid.Parse("c3333333-3333-3333-3333-333333333333");
    private static readonly Guid StoreSuspendedId = Guid.Parse("d4444444-4444-4444-4444-444444444444");
    private const string StoreASubdomain = "store-a-926";
    private const string StoreBSubdomain = "store-b-926";
    private const string StoreInactiveSubdomain = "store-inactive-926";
    private const string StoreSuspendedSubdomain = "store-suspended-926";
    private const string StoreBCuit = "20123456786";
    private const string StoreBLegalName = "Store B Fiscal SRL";
    private const string StoreInactiveCuit = "30712345671";
    private const string StoreSuspendedCuit = "27253819133";

    private readonly PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests> _fixture;
    private IntegrationTestFactory _factory = null!;
    private HttpClient _anonymous = null!;
    private HttpClient _storeAStaff = null!;
    private HttpClient _storeBStaff = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public StoresControllerSubdomainFiscalTests(
        PostgreSqlDatabaseFixture<StoresControllerSubdomainFiscalTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        // Billing on so Suspended is a real access state (IsActive can stay true).
        _factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(
            _fixture.ConnectionString,
            new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
            }));

        _anonymous = _factory.CreateClient();
        _storeAStaff = _factory.CreateClient();
        _storeBStaff = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedAsync();

        _storeAStaff.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Cashier", StoreAId));
        _storeBStaff.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreBId));
    }

    public async Task DisposeAsync()
    {
        _anonymous.Dispose();
        _storeAStaff.Dispose();
        _storeBStaff.Dispose();
    }

    [Fact]
    public async Task GetBySubdomain_CrossTenantStaff_Returns404_AndDoesNotLeakFiscalFields()
    {
        var response = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
        Assert.DoesNotContain(StoreBLegalName, body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetBySubdomain_CrossTenant_Unknown_Inactive_Suspended_ShareSame404_NoOracle()
    {
        var crossTenant = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");
        var unknown = await _storeAStaff.GetAsync("/api/stores/subdomain/no-such-store-926");
        var inactive = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreInactiveSubdomain}");
        var suspended = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreSuspendedSubdomain}");

        Assert.Equal(HttpStatusCode.NotFound, crossTenant.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inactive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, suspended.StatusCode);

        foreach (var response in new[] { crossTenant, unknown, inactive, suspended })
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
            Assert.DoesNotContain(StoreBLegalName, body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(StoreInactiveCuit, body, StringComparison.Ordinal);
            Assert.DoesNotContain(StoreSuspendedCuit, body, StringComparison.Ordinal);
            Assert.DoesNotContain("store_access_denied", body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task GetBySubdomain_OwnStoreStaff_Returns200_WithFiscalFields()
    {
        var response = await _storeBStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreBId, store.Id);
        Assert.Equal(StoreBCuit, store.Cuit);
        Assert.Equal(StoreBLegalName, store.LegalName);
        Assert.Equal("901-123456-7", store.GrossIncomeNumber);
        Assert.Equal(IvaCondition.Monotributo.ToString(), store.IvaCondition);
    }

    [Fact]
    public async Task GetBySubdomain_OwnStoreCashier_Returns200()
    {
        var response = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreASubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreAId, store.Id);
        Assert.Equal(StoreASubdomain, store.Subdomain);
    }

    [Fact]
    public async Task GetBySubdomain_OwnSuspendedStoreStaff_Returns200_NotStatusOracleForOthers()
    {
        // Own staff of a billing-Suspended (still IsActive) store may read meta (StoreMetaRead
        // via CanUseBilling). Cross-tenant probes of the same subdomain stay 404 above.
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken("Manager", StoreSuspendedId));

        var response = await client.GetAsync($"/api/stores/subdomain/{StoreSuspendedSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreSuspendedId, store.Id);
        Assert.Equal(StoreSuspendedCuit, store.Cuit);
    }

    [Fact]
    public async Task GetBySubdomain_Anonymous_Returns401()
    {
        var response = await _anonymous.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBCuit, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublicGetBySubdomain_Anonymous_ReturnsPublicFields_WithoutFiscal()
    {
        var response = await _anonymous.GetAsync($"/api/public/stores/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        // Truly private fiscal fields never leak to the anonymous payload.
        Assert.DoesNotContain("grossIncomeNumber", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ivaCondition", body, StringComparison.OrdinalIgnoreCase);
        // No other store's identity may leak on this anonymous payload.
        Assert.DoesNotContain(StoreInactiveCuit, body, StringComparison.Ordinal);
        Assert.DoesNotContain(StoreSuspendedCuit, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Store A Fiscal", body, StringComparison.OrdinalIgnoreCase);

        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreBId, store.Id);
        Assert.Equal(StoreBSubdomain, store.Subdomain);
        Assert.False(string.IsNullOrWhiteSpace(store.Name));
        // Consumer e-commerce gates (Ley 24.240 art. 4): the SELLER's own legal name and CUIT
        // are public identity on the anonymous payload (no other store's, ever).
        Assert.Equal(StoreBLegalName, store.LegalName);
        Assert.Equal(StoreBCuit, store.Cuit);
    }

    [Fact]
    public async Task GetBySubdomain_MixedCaseSubdomain_OwnStore_Returns200()
    {
        // DB stores lowercase; lookup must Normalize so mixed-case is not a false 404.
        var response = await _storeBStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain.ToUpperInvariant()}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreBId, store.Id);
        Assert.Equal(StoreBSubdomain, store.Subdomain);
        Assert.Equal(StoreBCuit, store.Cuit);
    }

    [Fact]
    public async Task GetBySubdomain_MixedCaseSubdomain_CrossTenant_Returns404_SameAsLower()
    {
        var lower = await _storeAStaff.GetAsync($"/api/stores/subdomain/{StoreBSubdomain}");
        var mixed = await _storeAStaff.GetAsync($"/api/stores/subdomain/Store-B-926");

        Assert.Equal(HttpStatusCode.NotFound, lower.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
    }

    [Fact]
    public async Task PublicGetBySubdomain_MixedCase_ReturnsSamePublicStore()
    {
        var lower = await _anonymous.GetAsync($"/api/public/stores/{StoreBSubdomain}");
        var upper = await _anonymous.GetAsync($"/api/public/stores/{StoreBSubdomain.ToUpperInvariant()}");

        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        Assert.Equal(HttpStatusCode.OK, upper.StatusCode);

        var a = await lower.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        var b = await upper.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(StoreBSubdomain, a.Subdomain);
        Assert.Equal(StoreBSubdomain, b.Subdomain);

        var upperBody = await upper.Content.ReadAsStringAsync();
        // The seller's own CUIT is now public identity on the anonymous payload (Ley 24.240
        // art. 4); the mixed-case path must return the exact same store payload.
        Assert.Contains(StoreBCuit, upperBody, StringComparison.Ordinal);
        Assert.Contains(StoreBLegalName, upperBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetBySubdomain_UnknownSubdomain_Returns404()
    {
        var response = await _storeAStaff.GetAsync("/api/stores/subdomain/no-such-store-926");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task SeedAsync()
    {
        await using var ctx = _fixture.CreateContext();
        var now = DateTime.UtcNow;

        if (!await ctx.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            ctx.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0,
                "B0",
                "Emprendedor",
                19999.00m,
                0m,
                1_500_001m,
                isSelfServe: true,
                now));
        }

        var storeA = new Store(StoreAId, "Store A", "Addr A", null, null, null, null, null, null, StoreASubdomain, now);
        var storeB = new Store(StoreBId, "Store B", "Addr B", null, null, null, null, null, null, StoreBSubdomain, now);
        storeB.UpdateFiscalData(
            StoreBCuit,
            StoreBLegalName,
            IvaCondition.Monotributo,
            "901-123456-7",
            new DateOnly(2020, 3, 1));

        var storeInactive = new Store(
            StoreInactiveId, "Store Inactive", "Addr I", null, null, null, null, null, null,
            StoreInactiveSubdomain, now);
        storeInactive.UpdateFiscalData(StoreInactiveCuit, "Inactive Fiscal SA", IvaCondition.Exento, "IIBB-I", new DateOnly(2019, 1, 1));
        storeInactive.Deactivate();

        var storeSuspended = new Store(
            StoreSuspendedId, "Store Suspended", "Addr S", null, null, null, null, null, null,
            StoreSuspendedSubdomain, now);
        storeSuspended.UpdateFiscalData(StoreSuspendedCuit, "Suspended Fiscal SA", IvaCondition.Monotributo, "IIBB-S", new DateOnly(2018, 6, 1));

        ctx.Stores.AddRange(storeA, storeB, storeInactive, storeSuspended);

        // Active trials for A/B so the gate is Full; Suspended for the suspended store
        // (IsActive remains true — the status oracle case Architect called out).
        ctx.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreAId, now, SubscriptionPlan.SeedIds.B0));
        ctx.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreBId, now, SubscriptionPlan.SeedIds.B0));
        var suspendedSub = StoreSubscription.CreateTrial(StoreSuspendedId, now, SubscriptionPlan.SeedIds.B0);
        SetProp(suspendedSub, nameof(StoreSubscription.Status), SubscriptionStatus.Suspended);
        SetProp(suspendedSub, nameof(StoreSubscription.SuspendedSince), now);
        SetProp(suspendedSub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);
        ctx.StoreSubscriptions.Add(suspendedSub);

        await ctx.SaveChangesAsync();

        using var scope = _factory.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>();
        cache.Invalidate(StoreAId);
        cache.Invalidate(StoreBId);
        cache.Invalidate(StoreSuspendedId);
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(
            name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private static string GenerateTestToken(string role, Guid storeId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLowerInvariant()}-926"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLowerInvariant()}-926"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("StoreId", storeId.ToString())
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
