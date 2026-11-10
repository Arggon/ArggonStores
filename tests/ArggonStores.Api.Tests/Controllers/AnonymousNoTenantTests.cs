using System.Net;
using System.Net.Http.Json;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using MercadoPago.Client.OAuth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Architect #1038 re-check: anonymous / no-middleware entry points must RunAs once the
/// store is known before any ITenantScoped query. Uses production
/// <see cref="TenantContext"/> (not <see cref="TestingDefaultPlatformTenantContext"/>).
/// </summary>
public class AnonymousNoTenantTests
    : IClassFixture<PostgreSqlDatabaseFixture<AnonymousNoTenantTests>>, IAsyncLifetime
{
    private static readonly Guid OAuthStoreId = Guid.Parse("a1a1a1a1-a1a1-a1a1-a1a1-a1a1a1a1a1a1");

    private readonly PostgreSqlDatabaseFixture<AnonymousNoTenantTests> _fixture;
    private ProductionTenantTestFactory _factory = null!;
    private HttpClient _client = null!;

    public AnonymousNoTenantTests(PostgreSqlDatabaseFixture<AnonymousNoTenantTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await SeedSharedAsync();

        _factory = new ProductionTenantTestFactory(
            _fixture.ConnectionString,
            configureConfiguration: config =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Billing:SubscriptionsEnabled"] = "true",
                    ["MerchantAgreement:SelfSignupEnabled"] = "true",
                    ["MercadoPagoApplication:ClientId"] = "APP_ID_TEST",
                    ["MercadoPagoApplication:ClientSecret"] = "APP_SECRET_TEST",
                    ["MercadoPagoApplication:RedirectUri"] =
                        "http://localhost/api/stores/settings/mercadopago/oauth/callback",
                    ["MercadoPagoApplication:UseTestToken"] = "true",
                    ["MercadoPagoApplication:OAuthSuccessRedirectUri"] = "http://localhost/success",
                    ["MercadoPagoApplication:OAuthFailureRedirectUri"] = "http://localhost/failure",
                });
            });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public void Factory_RegistersProductionTenantContext_NotTestingDefault()
    {
        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        Assert.IsType<TenantContext>(tenant);
        Assert.False(tenant.HasStore);
        Assert.False(tenant.IsPlatform);
    }

    [Fact]
    public async Task OAuthHandleAuthorizationCallback_WithProductionTenant_PersistsCredentials()
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var context = _fixture.CreateContext(tenant);

        var protector = new MockProtector();
        var http = new HttpClient(new FixedHandler(RouteOAuthResponses));
        var settings = Options.Create(new MercadoPagoApplicationSettings
        {
            ClientId = "APP_ID_TEST",
            ClientSecret = "APP_SECRET_TEST",
            RedirectUri = "http://localhost/api/stores/settings/mercadopago/oauth/callback",
            UseTestToken = true,
        });
        var service = new MercadoPagoOAuthService(
            settings,
            protector,
            context,
            new OAuthClient(),
            tenant,
            new NpgsqlDbExceptionInspector(),
            NullLogger<MercadoPagoOAuthService>.Instance,
            http);

        // Tenant starts unset — without RunAs inside the service this throws fail-closed.
        Assert.False(tenant.HasStore);
        var result = await service.HandleAuthorizationCallbackAsync(OAuthStoreId, "auth-code-123");

        Assert.False(result.IsError);

        using (tenant.RunAs(OAuthStoreId, "verify-oauth-settings"))
        {
            var row = await context.StoreSettings.SingleAsync(s => s.StoreId == OAuthStoreId);
            Assert.True(row.MercadoPagoEnabled);
            Assert.Equal("sandbox", row.MercadoPagoMode);
            Assert.Equal("3351884554", row.MercadoPagoUserId);
            Assert.Equal("ENC:TEST-ACCESS-TOKEN", row.MercadoPagoAccessTokenEncrypted);
        }
    }

    [Fact]
    public async Task Register_WithSubscriptionsEnabled_ProductionTenant_CreatesTrial()
    {
        var subdomain = $"nt-reg-{Guid.NewGuid():N}"[..20];
        var request = new CreateStoreDto
        {
            Name = "No-Tenant Register",
            Address = "1 Anon St",
            Subdomain = subdomain,
            OwnerUsername = $"owner-{subdomain}",
            OwnerPassword = "RegisterPass123!",
            AcceptTerms = true,
            AcceptDpa = true,
        };

        var response = await _client.PostAsJsonAsync("/api/stores/register", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RegisterStoreResponseDto>();
        Assert.NotNull(body);

        using var scope = _factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        Assert.IsType<TenantContext>(tenant);
        using (tenant.RunAs(body.StoreId, "verify-trial"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var sub = await db.StoreSubscriptions.SingleAsync();
            Assert.Equal(body.StoreId, sub.StoreId);
            Assert.Equal(SubscriptionStatus.Trial, sub.Status);
            Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PlanId);
        }
    }

    [Fact]
    public async Task AnonymousHappyPaths_WithProductionTenant_DoNotReturn500()
    {
        // Config (no DB tenant work)
        var features = await _client.GetAsync("/api/config/features");
        Assert.Equal(HttpStatusCode.OK, features.StatusCode);

        // Published agreement versions (documents are global, not ITenantScoped)
        var versions = await _client.GetAsync("/api/stores/agreement-versions");
        Assert.Equal(HttpStatusCode.OK, versions.StatusCode);

        // Public store by subdomain — RunAs(store) before StoreSettings
        var pub = await _client.GetAsync("/api/public/stores/anon-public");
        Assert.Equal(HttpStatusCode.OK, pub.StatusCode);

        // Auth login with bad password — Users/RefreshToken are not ITenantScoped
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { username = "nobody", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        // Marketplace search — RunAsPlatform inside service
        var market = await _client.GetAsync("/api/marketplace/search?q=test");
        Assert.True(
            (int)market.StatusCode is >= 200 and < 500,
            $"marketplace unexpected {(int)market.StatusCode}");
        Assert.NotEqual(HttpStatusCode.InternalServerError, market.StatusCode);

        // Register still works with subscriptions on (covered deeply above; smoke 201)
        var subdomain = $"nt-smk-{Guid.NewGuid():N}"[..20];
        var register = await _client.PostAsJsonAsync("/api/stores/register", new CreateStoreDto
        {
            Name = "Smoke Store",
            Address = "2 Smoke St",
            Subdomain = subdomain,
            OwnerUsername = $"owner-{subdomain}",
            OwnerPassword = "RegisterPass123!",
            AcceptTerms = true,
            AcceptDpa = true,
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
    }

    private async Task SeedSharedAsync()
    {
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;

        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Band 0",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            utcNow: now));

        context.Stores.Add(new Store(
            OAuthStoreId, "OAuth No-Tenant Store", "1 OAuth", null, null, null, null, null, null, "oauth-nt", now));
        context.Stores.Add(new Store(
            Guid.Parse("b2b2b2b2-b2b2-b2b2-b2b2-b2b2b2b2b2b2"),
            "Anon Public Store", "2 Public", null, null, null, null, null, null, "anon-public", now));
        context.StoreSettings.Add(new StoreSettings(
            Guid.NewGuid(), Guid.Parse("b2b2b2b2-b2b2-b2b2-b2b2-b2b2b2b2b2b2")));

        await context.SaveChangesAsync();
    }

    private static HttpResponseMessage RouteOAuthResponses(HttpRequestMessage request)
    {
        var uri = request.RequestUri?.ToString() ?? string.Empty;
        if (uri.Contains("/users/me", StringComparison.Ordinal))
        {
            return Json(HttpStatusCode.OK, """{"id":3351884554,"email":"seller-test@testuser.com"}""");
        }

        return Json(HttpStatusCode.OK, """
            {
              "access_token": "TEST-ACCESS-TOKEN",
              "token_type": "Bearer",
              "expires_in": 15552000,
              "scope": "offline_access read write",
              "user_id": 3351884554,
              "refresh_token": "TG-SANDBOX-REFRESH",
              "public_key": "TEST-public-key",
              "live_mode": false
            }
            """);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class MockProtector : IStoreCredentialProtector
    {
        public Task<string> EncryptAsync(string plaintext, CancellationToken cancellationToken = default) =>
            Task.FromResult($"ENC:{plaintext}");

        public Task<string> DecryptAsync(string ciphertext, CancellationToken cancellationToken = default) =>
            Task.FromResult(ciphertext.StartsWith("ENC:", StringComparison.Ordinal)
                ? ciphertext["ENC:".Length..]
                : ciphertext);
    }

    private sealed class FixedHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public FixedHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_handler(request));
    }
}
