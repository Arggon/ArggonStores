using System.Net;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using ErrorOr;
using MercadoPago.Client.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// #1049 / #1038 S2: the MP "already linked to another store" check must see across
/// stores. Under a store tenant (or after a naive RunAs(targetStore)) HasQueryFilter
/// hides the other store's StoreSettings — without RunAsPlatform the refusal silently
/// misses and store B can link the same MP user.
/// </summary>
public class MercadoPagoOAuthCrossStoreLinkPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoOAuthCrossStoreLinkPostgreSqlTests>>
{
    private static readonly Guid StoreA = Guid.Parse("a1049000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreB = Guid.Parse("b1049000-0000-0000-0000-00000000000b");
    private const string MpUserX = "3351884554";

    private const string SandboxTokenResponse = """
        {
          "access_token": "TEST-ACCESS-TOKEN",
          "token_type": "Bearer",
          "expires_in": 15552000,
          "scope": "offline_access read write",
          "user_id": 3351884554,
          "refresh_token": "TG-SANDBOX-REFRESH",
          "public_key": "TEST-public_key",
          "live_mode": false
        }
        """;

    private const string UsersMeResponse = """
        {
          "id": 3351884554,
          "email": "seller-test@testuser.com",
          "nickname": "TESTUSER123"
        }
        """;

    private readonly PostgreSqlDatabaseFixture<MercadoPagoOAuthCrossStoreLinkPostgreSqlTests> _fixture;

    public MercadoPagoOAuthCrossStoreLinkPostgreSqlTests(
        PostgreSqlDatabaseFixture<MercadoPagoOAuthCrossStoreLinkPostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CrossStoreMpUser_HiddenUnderStoreTenant_FoundUnderPlatform_CallbackRefuses()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(StoreA, "MP Store A", "1 A St", null, null, null, null, null, null, "mp-a-1049", now));
            seed.Stores.Add(new Store(StoreB, "MP Store B", "1 B St", null, null, null, null, null, null, "mp-b-1049", now));
            var settingsA = new StoreSettings(Guid.NewGuid(), StoreA);
            settingsA.UpdateMercadoPagoCredentials(
                enabled: true,
                accessTokenEncrypted: "ENC:A",
                publicKey: "TEST-a",
                webhookSecretEncrypted: null,
                mode: "sandbox",
                collectorId: MpUserX,
                userId: MpUserX,
                refreshTokenEncrypted: null,
                authorizedAt: now,
                sellerEmail: "a@testuser.com");
            seed.StoreSettings.Add(settingsA);
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);

        // Red proof: under store B's tenant the other store's MP user is invisible —
        // the pre-#1038 check (no RunAsPlatform) would miss and allow B to link X.
        Guid? underStoreB;
        using (tenant.RunAs(StoreB, "red-proof-store-b"))
        {
            underStoreB = await ctx.StoreSettings
                .AsNoTracking()
                .Where(s => s.StoreId != StoreB
                    && (s.MercadoPagoUserId == MpUserX || s.MercadoPagoCollectorId == MpUserX))
                .Select(s => (Guid?)s.StoreId)
                .FirstOrDefaultAsync();
        }

        Assert.Null(underStoreB);

        Guid? underPlatform;
        using (tenant.RunAsPlatform("mercadopago-link-cross-store-check"))
        {
            underPlatform = await ctx.StoreSettings
                .AsNoTracking()
                .Where(s => s.StoreId != StoreB
                    && (s.MercadoPagoUserId == MpUserX || s.MercadoPagoCollectorId == MpUserX))
                .Select(s => (Guid?)s.StoreId)
                .FirstOrDefaultAsync();
        }

        Assert.Equal(StoreA, underPlatform);

        var service = CreateService(ctx, tenant);
        var result = await service.HandleAuthorizationCallbackAsync(StoreB, "auth-code-b");

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Contains("otra tienda", result.FirstError.Description, StringComparison.OrdinalIgnoreCase);

        // Store B must remain unlinked.
        using (tenant.RunAs(StoreB, "assert-b-unlinked"))
        {
            var b = await ctx.StoreSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StoreId == StoreB);
            Assert.True(b is null || b.MercadoPagoUserId != MpUserX);
        }
    }

    private static MercadoPagoOAuthService CreateService(PosDbContext db, ITenantContext tenant)
    {
        var protector = new Mock<IStoreCredentialProtector>();
        protector
            .Setup(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string value, CancellationToken _) => $"ENC:{value}");

        var settings = Options.Create(new MercadoPagoApplicationSettings
        {
            ClientId = "APP_ID_1049",
            ClientSecret = "APP_SECRET_1049",
            RedirectUri = "http://localhost:5000/api/stores/settings/mercadopago/oauth/callback",
            AccessToken = "PLATFORM_ACCESS_TOKEN",
            UseTestToken = true
        });

        var handler = new FakeHttpMessageHandler(request =>
            request.Uri.Contains("/users/me", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, UsersMeResponse)
                : JsonResponse(HttpStatusCode.OK, SandboxTokenResponse));

        return new MercadoPagoOAuthService(
            settings,
            protector.Object,
            db,
            new OAuthClient(),
            tenant,
            new NpgsqlDbExceptionInspector(),
            NullLogger<MercadoPagoOAuthService>.Instance,
            new HttpClient(handler));
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string content)
        => new(status)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<CapturedRequest, HttpResponseMessage> _responder;

        public FakeHttpMessageHandler(Func<CapturedRequest, HttpResponseMessage> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            return Task.FromResult(_responder(new CapturedRequest(request.RequestUri?.ToString() ?? string.Empty, body)));
        }
    }

    private sealed record CapturedRequest(string Uri, string Body);
}
