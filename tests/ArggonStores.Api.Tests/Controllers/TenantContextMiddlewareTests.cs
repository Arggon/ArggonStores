using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// API tests for <c>TenantContextMiddleware</c> (#1006 S1 / Architect #1038 round 5):
/// JWT and storefront subdomain set <c>ITenantContext</c>; JWT storefront fallback
/// only when no subdomain was presented and the route is not token-decides-store;
/// unknown/inactive subdomain leaves tenant unset (#1019 ResolveRequiredStoreAsync → 404).
/// </summary>
public class TenantContextMiddlewareTests
    : IClassFixture<PostgreSqlDatabaseFixture<TenantContextMiddlewareTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid UserStoreAId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid UserStoreBId = Guid.Parse("22222222-bbbb-bbbb-bbbb-222222222222");
    private static readonly Guid UserWithoutStoreId = Guid.Parse("33333333-cccc-cccc-cccc-333333333333");
    private static readonly Guid CustomerId = Guid.Parse("44444444-dddd-dddd-dddd-444444444444");
    private static readonly Guid OrderAId = Guid.Parse("55555555-aaaa-aaaa-aaaa-555555555555");
    private const string StoreASubdomain = "tenant-probe-store";
    private const string StoreBSubdomain = "tenant-probe-store-b";
    private const string OrderAToken = "middleware-r5-order-token-a";

    private readonly PostgreSqlDatabaseFixture<TenantContextMiddlewareTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public TenantContextMiddlewareTests(PostgreSqlDatabaseFixture<TenantContextMiddlewareTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new ProductionTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task JwtWithStoreId_SetsTenantContext()
    {
        SetStaffAuthorization(UserStoreAId, StoreAId);

        var response = await _client.GetAsync("/__test/tenant-context");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Equal(StoreAId, body.StoreId);
    }

    [Fact]
    public async Task JwtMissingStoreId_LeavesTenantUnset_AndRequireStoreReturns403()
    {
        SetStaffAuthorization(UserWithoutStoreId, storeId: null);

        var probe = await _client.GetAsync("/__test/tenant-context");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        // Production TenantContext starts unset; middleware leaves it alone when the JWT
        // has no StoreId, so !HasStore && !IsPlatform and RequireStore → 403.
        Assert.False(body.IsPlatform);
        Assert.Null(body.StoreId);

        // ProductsController is protected by [RequireStore]; missing claim → 403.
        var products = await _client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.Forbidden, products.StatusCode);
    }

    [Fact]
    public async Task StorefrontSubdomain_SetsTenantContext()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        // Testing probe reuses the storefront subdomain → RunAs path (see middleware).
        var response = await _client.GetAsync($"/__test/tenant-context?subdomain={StoreASubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Equal(StoreAId, body.StoreId);
    }

    /// <summary>
    /// Architect #1038 round 5: no subdomain + staff JWT on /api/storefront → JWT store.
    /// </summary>
    [Fact]
    public async Task Storefront_NoSubdomain_StaffJwt_SetsTenantToJwtStore()
    {
        SetStaffAuthorization(UserStoreAId, StoreAId);

        var orders = await _client.GetAsync("/api/storefront/orders");
        Assert.Equal(HttpStatusCode.OK, orders.StatusCode);
        var page = await orders.Content.ReadFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Contains(page.Items, o => o.Id == OrderAId);

        // Probe path without subdomain uses the non-storefront JWT branch — same end state.
        var probe = await _client.GetAsync("/__test/tenant-context");
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.Equal(StoreAId, body.StoreId);
    }

    /// <summary>
    /// Subdomain A wins over store-B JWT; B's staff cannot read A's private order.
    /// </summary>
    [Fact]
    public async Task Storefront_SubdomainA_PlusStoreBJwt_KeepsTenantA_AndBlocksBPrivateAccess()
    {
        SetStaffAuthorization(UserStoreBId, StoreBId);

        var probe = await _client.GetAsync($"/__test/tenant-context?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.True(body.HasStore);
        Assert.Equal(StoreAId, body.StoreId);
        Assert.NotEqual(StoreBId, body.StoreId);

        // Private staff endpoint authorizes via User.GetStoreId() (B), so A's order is invisible.
        var order = await _client.GetAsync($"/api/storefront/orders/{OrderAId}?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, order.StatusCode);

        // List scoped to JWT B under tenant A → empty (fail-closed filter clash).
        var list = await _client.GetAsync($"/api/storefront/orders?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = await list.Content.ReadFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.DoesNotContain(page.Items, o => o.Id == OrderAId);
    }

    /// <summary>
    /// Unknown subdomain + staff JWT must leave tenant unset and 404 (#1019 / Security P2).
    /// </summary>
    [Fact]
    public async Task Storefront_UnknownSubdomain_PlusStaffJwt_LeavesTenantUnset_AndReturns404()
    {
        SetStaffAuthorization(UserStoreAId, StoreAId);

        var probe = await _client.GetAsync("/__test/tenant-context?subdomain=does-not-exist-r5");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Null(body.StoreId);

        var categories = await _client.GetAsync("/api/storefront/categories?subdomain=does-not-exist-r5");
        Assert.Equal(HttpStatusCode.NotFound, categories.StatusCode);
    }

    /// <summary>
    /// Inactive subdomain is a lookup miss: tenant unset, ResolveRequiredStoreAsync → 404.
    /// </summary>
    [Fact]
    public async Task Storefront_InactiveSubdomain_PlusStaffJwt_LeavesTenantUnset_AndReturns404()
    {
        SetStaffAuthorization(UserStoreAId, StoreAId);

        var probe = await _client.GetAsync("/__test/tenant-context?subdomain=tenant-probe-inactive");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        Assert.False(body.IsPlatform);

        var categories = await _client.GetAsync("/api/storefront/categories?subdomain=tenant-probe-inactive");
        Assert.Equal(HttpStatusCode.NotFound, categories.StatusCode);
    }

    [Fact]
    public async Task Storefront_CustomerJwt_NeverSetsStore()
    {
        SetCustomerAuthorization(CustomerId);

        var probe = await _client.GetAsync("/__test/tenant-context");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Null(body.StoreId);

        // Storefront without subdomain: customer has no StoreId claim → unset.
        var storefrontProbe = await _client.GetAsync($"/__test/tenant-context?subdomain={StoreASubdomain}");
        var storefrontBody = await storefrontProbe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(storefrontBody);
        // Subdomain alone still sets the storefront tenant (public resolution).
        Assert.True(storefrontBody.HasStore);
        Assert.Equal(StoreAId, storefrontBody.StoreId);
    }

    [Fact]
    public async Task Storefront_Anonymous_NoSubdomain_LeavesTenantUnset()
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var probe = await _client.GetAsync("/__test/tenant-context");
        Assert.Equal(HttpStatusCode.OK, probe.StatusCode);
        var body = await probe.Content.ReadFromJsonAsync<TenantProbeDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.HasStore);
        Assert.False(body.IsPlatform);
        Assert.Null(body.StoreId);
    }

    /// <summary>
    /// Token-only status with another store's staff JWT: token decides the store (no 500).
    /// </summary>
    [Fact]
    public async Task Storefront_TokenOnlyStatus_WithOtherStoreStaffJwt_ReturnsTokenStoreOrder()
    {
        SetStaffAuthorization(UserStoreBId, StoreBId);

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/storefront/orders/status");
        request.Headers.Add("X-Order-Token", OrderAToken);
        request.Headers.Authorization = _client.DefaultRequestHeaders.Authorization;

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PublicOrderDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(OrderAId, body.Id);
    }

    /// <summary>
    /// Token-only payment-preference with another store's staff JWT: token decides store.
    /// </summary>
    [Fact]
    public async Task Storefront_TokenOnlyPaymentPreference_WithOtherStoreStaffJwt_DoesNot500()
    {
        SetStaffAuthorization(UserStoreBId, StoreBId);

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/storefront/orders/{OrderAId}/payment-preference");
        request.Headers.Add("X-Order-Token", OrderAToken);
        request.Headers.Authorization = _client.DefaultRequestHeaders.Authorization;
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await _client.SendAsync(request);

        // Must not 500 from RunAs store-switch. Preference may 400 without MP credentials;
        // either way the token path must complete under the order's store.
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest,
            $"Unexpected status {(int)response.StatusCode}");
    }

    private void SetStaffAuthorization(Guid userId, Guid? storeId, string role = "Manager")
    {
        var token = GenerateStaffToken(userId, role, storeId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private void SetCustomerAuthorization(Guid customerId)
    {
        var token = GenerateCustomerToken(customerId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateStaffToken(Guid userId, string role, Guid? storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GenerateCustomerToken(Guid customerId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(CustomClaims.UserId, customerId.ToString()),
            new(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType),
            new(JwtRegisteredClaimNames.Email, "customer-r5@example.com"),
            new(JwtRegisteredClaimNames.Sub, customerId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        var storeA = new Store(
            StoreAId,
            "Tenant Probe Store",
            "1 Probe Ave",
            null, null, null, null, null, null,
            StoreASubdomain,
            now);
        var storeB = new Store(
            StoreBId,
            "Tenant Probe Store B",
            "2 Probe Ave",
            null, null, null, null, null, null,
            StoreBSubdomain,
            now);
        var inactive = new Store(
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            "Inactive Probe Store",
            "3 Probe Ave",
            null, null, null, null, null, null,
            "tenant-probe-inactive",
            now);
        inactive.Deactivate();

        var userA = new User
        {
            Id = UserStoreAId,
            Username = "manager-store-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Store A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = now
        };
        var userB = new User
        {
            Id = UserStoreBId,
            Username = "manager-store-b",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Store B",
            Role = UserRole.Manager,
            StoreId = StoreBId,
            IsActive = true,
            CreatedAt = now
        };
        var userWithout = new User
        {
            Id = UserWithoutStoreId,
            Username = "manager-no-store",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Without Store",
            Role = UserRole.Manager,
            StoreId = null,
            IsActive = true,
            CreatedAt = now
        };

        var orderA = new EcommerceOrder(
            OrderAId,
            StoreAId,
            Guid.Empty,
            OrderAToken,
            "Probe Customer",
            "probe@example.com",
            null,
            FulfillmentMethod.Pickup,
            null, null, null, null, null, null,
            10m, 1m, 11m,
            now,
            EcommerceOrderStatus.PendingPayment,
            PaymentStatus.Pending,
            null,
            now)
        {
            Items = []
        };

        await context.Stores.AddRangeAsync(storeA, storeB, inactive);
        await context.Users.AddRangeAsync(userA, userB, userWithout);
        await context.EcommerceOrders.AddAsync(orderA);
        await context.SaveChangesAsync();
    }

    private sealed class TenantProbeDto
    {
        public bool HasStore { get; set; }
        public bool IsPlatform { get; set; }
        public Guid? StoreId { get; set; }
    }
}
