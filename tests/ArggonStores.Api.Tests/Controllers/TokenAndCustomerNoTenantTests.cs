using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Architect #1038 round 3: storefront token-only paths and customer cross-store
/// account paths must not throw fail-closed under production <see cref="TenantContext"/>.
/// Also proves customer A ↛ B and store-B token ↛ store-A data.
/// </summary>
public class TokenAndCustomerNoTenantTests
    : IClassFixture<PostgreSqlDatabaseFixture<TokenAndCustomerNoTenantTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string StrongPassword = "Passw0rd1!";
    private const string StoreAPublicKey = "APP_USR-PUBLIC_KEY_STORE_A_NT";
    private const string StoreBPublicKey = "APP_USR-PUBLIC_KEY_STORE_B_NT";
    private const string PreferenceJson = """
        {
          "id": "pref-nt-1",
          "init_point": "https://www.mercadopago.com.ar/checkout/v1/redirect?pref=pref-nt-1",
          "sandbox_init_point": "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-nt-1"
        }
        """;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Guid StoreAId = Guid.Parse("d1d1d1d1-d1d1-d1d1-d1d1-d1d1d1d1d1d1");
    private static readonly Guid StoreBId = Guid.Parse("d2d2d2d2-d2d2-d2d2-d2d2-d2d2d2d2d2d2");
    private static readonly Guid OrderAId = Guid.Parse("e1e1e1e1-e1e1-e1e1-e1e1-e1e1e1e1e1e1");
    private static readonly Guid OrderBId = Guid.Parse("e2e2e2e2-e2e2-e2e2-e2e2-e2e2e2e2e2e2");
    private static readonly Guid GuestOrderId = Guid.Parse("e3e3e3e3-e3e3-e3e3-e3e3-e3e3e3e3e3e3");
    private static readonly Guid CustomerBOrderId = Guid.Parse("e4e4e4e4-e4e4-e4e4-e4e4-e4e4e4e4e4e4");

    private const string TokenA = "nt-order-token-store-a";
    private const string TokenB = "nt-order-token-store-b";
    private const string GuestEmail = "guest-claim-nt@example.com";

    private readonly PostgreSqlDatabaseFixture<TokenAndCustomerNoTenantTests> _fixture;
    private ProductionTenantTestFactory _factory = null!;
    private HttpClient _client = null!;

    public TokenAndCustomerNoTenantTests(PostgreSqlDatabaseFixture<TokenAndCustomerNoTenantTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await SeedAsync();

        _factory = new ProductionTenantTokenFactory(_fixture.ConnectionString);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SeedEncryptedCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public void Factory_UsesProductionTenantContext()
    {
        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        Assert.IsType<TenantContext>(tenant);
        Assert.False(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
    }

    [Fact]
    public async Task StorefrontOrderStatus_WithTokenOnly_ProductionTenant_Returns200()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/storefront/orders/status");
        request.Headers.Add("X-Order-Token", TokenA);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PublicOrderDto>(JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(OrderAId, body.Id);
        Assert.Equal(110m, body.Total);
    }

    [Fact]
    public async Task StorefrontPaymentPreference_WithTokenOnly_ProductionTenant_ReturnsOwningStoreKey()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{OrderAId}/payment-preference");
        request.Headers.Add("X-Order-Token", TokenA);
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(StoreAPublicKey, doc.RootElement.GetProperty("publicKey").GetString());
        Assert.NotEqual(StoreBPublicKey, doc.RootElement.GetProperty("publicKey").GetString());
    }

    [Fact]
    public async Task StorefrontToken_ForStoreB_CannotReachStoreA_Data()
    {
        // Status with B's token must only surface B's order (not A's).
        var status = new HttpRequestMessage(HttpMethod.Get, "/api/storefront/orders/status");
        status.Headers.Add("X-Order-Token", TokenB);
        var statusResponse = await _client.SendAsync(status);
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        var statusBody = await statusResponse.Content.ReadFromJsonAsync<PublicOrderDto>(JsonOptions);
        Assert.NotNull(statusBody);
        Assert.Equal(OrderBId, statusBody.Id);
        Assert.NotEqual(OrderAId, statusBody.Id);

        // Preference: B's token + A's order id → mismatch (never Store A's public key).
        var mismatch = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{OrderAId}/payment-preference");
        mismatch.Headers.Add("X-Order-Token", TokenB);
        mismatch.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        var mismatchResponse = await _client.SendAsync(mismatch);
        Assert.Equal(HttpStatusCode.BadRequest, mismatchResponse.StatusCode);
        var mismatchBody = await mismatchResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreAPublicKey, mismatchBody, StringComparison.Ordinal);

        // Preference: B's token + B's order → Store B's key only.
        var okB = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders/{OrderBId}/payment-preference");
        okB.Headers.Add("X-Order-Token", TokenB);
        okB.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        var okBResponse = await _client.SendAsync(okB);
        Assert.Equal(HttpStatusCode.OK, okBResponse.StatusCode);
        using var doc = JsonDocument.Parse(await okBResponse.Content.ReadAsStringAsync());
        Assert.Equal(StoreBPublicKey, doc.RootElement.GetProperty("publicKey").GetString());
        Assert.NotEqual(StoreAPublicKey, doc.RootElement.GetProperty("publicKey").GetString());
    }

    [Fact]
    public async Task CustomerRegister_GuestClaim_ProductionTenant_LinksOrder()
    {
        var auth = await RegisterAsync(GuestEmail);

        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        using (tenant.RunAs(StoreAId, "verify-guest-claim"))
        {
            var order = await db.EcommerceOrders.SingleAsync(o => o.Id == GuestOrderId);
            Assert.Equal(auth.Customer.Id, order.CustomerId);
        }
    }

    [Fact]
    public async Task CustomerOrders_ListAndDetail_ProductionTenant_ReturnsOwnedOrders()
    {
        var authA = await RegisterAsync($"cust-a-{Guid.NewGuid():N}@example.com");
        await ClaimOrderForCustomerAsync(OrderAId, authA.Customer.Id, StoreAId);

        var list = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders", authA.AccessToken);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = await list.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Contains(page.Items, o => o.Id == OrderAId);

        var detail = await SendAuthorizedAsync(HttpMethod.Get, $"/api/account/orders/{OrderAId}", authA.AccessToken);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailBody = await detail.Content.ReadFromJsonAsync<CustomerOrderDetailDto>(JsonOptions);
        Assert.NotNull(detailBody);
        Assert.Equal(OrderAId, detailBody.Id);
        Assert.Equal(StoreAId, detailBody.StoreId);
    }

    [Fact]
    public async Task CustomerA_CannotSeeOrPay_CustomerB_Orders()
    {
        var authA = await RegisterAsync($"iso-a-{Guid.NewGuid():N}@example.com");
        var authB = await RegisterAsync($"iso-b-{Guid.NewGuid():N}@example.com");
        await ClaimOrderForCustomerAsync(CustomerBOrderId, authB.Customer.Id, StoreBId);

        var list = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/orders", authA.AccessToken);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var page = await list.Content.ReadFromJsonAsync<PaginatedResponse<CustomerOrderDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.DoesNotContain(page.Items, o => o.Id == CustomerBOrderId);

        var detail = await SendAuthorizedAsync(
            HttpMethod.Get, $"/api/account/orders/{CustomerBOrderId}", authA.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);

        var pay = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{CustomerBOrderId}/payment-preference");
        pay.Headers.Authorization = new("Bearer", authA.AccessToken);
        var payResponse = await SendWithFreshAntiforgeryTokenAsync(pay, authA.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, payResponse.StatusCode);
        var payBody = await payResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain(StoreBPublicKey, payBody, StringComparison.Ordinal);
        Assert.DoesNotContain("pref-nt", payBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CustomerPayNow_ProductionTenant_OwnedPendingOrder_Succeeds()
    {
        var auth = await RegisterAsync($"pay-{Guid.NewGuid():N}@example.com");
        await ClaimOrderForCustomerAsync(OrderAId, auth.Customer.Id, StoreAId);

        var pay = new HttpRequestMessage(HttpMethod.Post, $"/api/account/orders/{OrderAId}/payment-preference");
        pay.Headers.Authorization = new("Bearer", auth.AccessToken);
        var response = await SendWithFreshAntiforgeryTokenAsync(pay, auth.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentPreferenceResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.InitPoint));
        Assert.False(string.IsNullOrWhiteSpace(body.PreferenceId));
    }

    private async Task SeedAsync()
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;

        context.Stores.AddRange(
            new Store(StoreAId, "NT Store A", "1 A St", null, null, null, null, null, null, "nt-store-a", now),
            new Store(StoreBId, "NT Store B", "2 B St", null, null, null, null, null, null, "nt-store-b", now));

        context.EcommerceOrders.AddRange(
            CreatePendingOrder(OrderAId, StoreAId, TokenA, "a@example.com", now),
            CreatePendingOrder(OrderBId, StoreBId, TokenB, "b@example.com", now),
            CreatePendingOrder(GuestOrderId, StoreAId, "nt-guest-token", GuestEmail, now.AddMinutes(-5)),
            CreatePendingOrder(CustomerBOrderId, StoreBId, "nt-cust-b-token", "cust-b-seed@example.com", now.AddMinutes(-3)));

        await context.SaveChangesAsync();
    }

    private async Task SeedEncryptedCredentialsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        async Task AddSettings(Guid storeId, string publicKey, string accessToken)
        {
            using (tenant.RunAs(storeId, "seed-mp-settings"))
            {
                var settings = new StoreSettings(Guid.NewGuid(), storeId);
                settings.UpdateMercadoPagoCredentials(
                    enabled: true,
                    accessTokenEncrypted: await protector.EncryptAsync(accessToken),
                    publicKey: publicKey,
                    webhookSecretEncrypted: null,
                    mode: "prod",
                    collectorId: null,
                    userId: null,
                    refreshTokenEncrypted: null);
                db.StoreSettings.Add(settings);
                await db.SaveChangesAsync();
            }
        }

        await AddSettings(StoreAId, StoreAPublicKey, "APP_USR-ACCESS_TOKEN_STORE_A_NT");
        await AddSettings(StoreBId, StoreBPublicKey, "APP_USR-ACCESS_TOKEN_STORE_B_NT");
    }

    private async Task ClaimOrderForCustomerAsync(Guid orderId, Guid customerId, Guid storeId)
    {
        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        using (tenant.RunAs(storeId, "seed-claim-order"))
        {
            var order = await db.EcommerceOrders.SingleAsync(o => o.Id == orderId);
            order.SetCustomer(customerId);
            await db.SaveChangesAsync();
        }
    }

    private static EcommerceOrder CreatePendingOrder(
        Guid id, Guid storeId, string token, string email, DateTime now) =>
        new(
            id,
            storeId,
            Guid.NewGuid(),
            token,
            "NT Customer",
            email,
            null,
            FulfillmentMethod.Delivery,
            "123 Main",
            null,
            "City",
            null,
            null,
            null,
            100m,
            10m,
            110m,
            now);

    private async Task<CustomerAuthResponse> RegisterAsync(string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "NT Customer"
            })
        };
        var response = await SendWithFreshAntiforgeryTokenAsync(request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth;
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string url, string bearer)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", bearer);
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(
        HttpRequestMessage request, string? bearerToken = null)
    {
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        if (!string.IsNullOrEmpty(bearerToken))
        {
            tokenRequest.Headers.Authorization = new("Bearer", bearerToken);
        }

        var tokenResponse = await _client.SendAsync(tokenRequest);
        tokenResponse.EnsureSuccessStatusCode();
        var payload = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(JsonOptions);
        Assert.NotNull(payload);

        request.Headers.Remove(AntiforgeryHeader);
        request.Headers.Add(AntiforgeryHeader, payload.Token);
        return await _client.SendAsync(request);
    }

    private sealed class StubPreferenceHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken) =>
            Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(
                201, new Dictionary<string, string>(), content));
    }

    private sealed class ProductionTenantTokenFactory : ProductionTenantTestFactory
    {
        public ProductionTenantTokenFactory(string connectionString)
            : base(
                connectionString,
                configureServices: services =>
                {
                    services.AddSingleton(_ => new MercadoPago.Client.Preference.PreferenceClient(
                        new StubPreferenceHttpClient(PreferenceJson)));
                },
                configureConfiguration: config =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",
                    });
                })
        {
        }
    }
}
