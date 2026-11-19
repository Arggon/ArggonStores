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
/// #1054: DB unique index on linked MercadoPagoUserId — index presence, same-store
/// re-link idempotency, and the concurrent two-store race (one Success, one Conflict).
/// </summary>
public class MercadoPagoUserIdUniqueIndexPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoUserIdUniqueIndexPostgreSqlTests>>
{
    private static readonly Guid StoreA = Guid.Parse("a1054000-0000-0000-0000-00000000000a");
    private static readonly Guid StoreB = Guid.Parse("b1054000-0000-0000-0000-00000000000b");
    private const string MpUserX = "4451995665";

    private const string SandboxTokenResponse = """
        {
          "access_token": "TEST-ACCESS-TOKEN-1054",
          "token_type": "Bearer",
          "expires_in": 15552000,
          "scope": "offline_access read write",
          "user_id": 4451995665,
          "refresh_token": "TG-SANDBOX-REFRESH-1054",
          "public_key": "TEST-public_key-1054",
          "live_mode": false
        }
        """;

    private const string UsersMeResponse = """
        {
          "id": 4451995665,
          "email": "seller-1054@testuser.com",
          "nickname": "TESTUSER1054"
        }
        """;

    private readonly PostgreSqlDatabaseFixture<MercadoPagoUserIdUniqueIndexPostgreSqlTests> _fixture;

    public MercadoPagoUserIdUniqueIndexPostgreSqlTests(
        PostgreSqlDatabaseFixture<MercadoPagoUserIdUniqueIndexPostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Migrations_CreatePartialUniqueIndexOnMercadoPagoUserId()
    {
        await using var context = _fixture.CreateContext();
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ix.indisunique,
                   ixv.indexdef
            FROM pg_indexes ixv
            JOIN pg_class c ON c.relname = ixv.indexname
            JOIN pg_index ix ON ix.indexrelid = c.oid
            WHERE ixv.tablename = 'StoreSettings'
              AND ixv.indexname = 'UX_StoreSettings_MercadoPagoUserId'
            """;

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "UX_StoreSettings_MercadoPagoUserId must exist after migrations.");
        Assert.True(reader.GetBoolean(0), "Index must be unique.");
        var indexDef = reader.GetString(1);
        Assert.Contains("MercadoPagoUserId", indexDef, StringComparison.Ordinal);
        Assert.Contains("IS NOT NULL", indexDef, StringComparison.OrdinalIgnoreCase);
        Assert.False(await reader.ReadAsync(), "Exactly one index with that name.");
    }

    [Fact]
    public async Task SameStoreRelink_SameMpUser_IsIdempotentSuccess()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(StoreA, "MP Store A 1054", "1 A St", null, null, null, null, null, null, "mp-a-1054", now));
            var settingsA = new StoreSettings(Guid.NewGuid(), StoreA);
            settingsA.UpdateMercadoPagoCredentials(
                enabled: true,
                accessTokenEncrypted: "ENC:OLD",
                publicKey: "TEST-old",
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
        var service = CreateService(ctx, tenant);

        var result = await service.HandleAuthorizationCallbackAsync(StoreA, "auth-code-relink");

        Assert.False(result.IsError);
        using (tenant.RunAs(StoreA, "assert-relink"))
        {
            var row = await ctx.StoreSettings.AsNoTracking().SingleAsync(s => s.StoreId == StoreA);
            Assert.Equal(MpUserX, row.MercadoPagoUserId);
            Assert.Equal("ENC:TEST-ACCESS-TOKEN-1054", row.MercadoPagoAccessTokenEncrypted);
        }
    }

    [Fact]
    public async Task ConcurrentTwoStoreLink_SameMpUser_OneSuccessOneConflict()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(StoreA, "MP Store A 1054", "1 A St", null, null, null, null, null, null, "mp-a-1054r", now));
            seed.Stores.Add(new Store(StoreB, "MP Store B 1054", "1 B St", null, null, null, null, null, null, "mp-b-1054r", now));
            await seed.SaveChangesAsync();
        }

        // Separate contexts + tenants: EF is not thread-safe; mirrors two OAuth callbacks.
        var tenantA = new TenantContext(NullLogger<TenantContext>.Instance);
        var tenantB = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctxA = _fixture.CreateContext(tenantA);
        await using var ctxB = _fixture.CreateContext(tenantB);
        var serviceA = CreateService(ctxA, tenantA);
        var serviceB = CreateService(ctxB, tenantB);

        var results = await Task.WhenAll(
            serviceA.HandleAuthorizationCallbackAsync(StoreA, "auth-code-a"),
            serviceB.HandleAuthorizationCallbackAsync(StoreB, "auth-code-b"));

        var successes = results.Count(r => !r.IsError);
        var conflicts = results.Count(r => r.IsError && r.FirstError.Type == ErrorType.Conflict);
        Assert.Equal(1, successes);
        Assert.Equal(1, conflicts);

        var loser = results.Single(r => r.IsError);
        Assert.Contains("otra tienda", loser.FirstError.Description, StringComparison.OrdinalIgnoreCase);

        await using var verify = _fixture.CreateContext();
        var linked = await verify.StoreSettings.AsNoTracking()
            .Where(s => s.MercadoPagoUserId == MpUserX)
            .Select(s => s.StoreId)
            .ToListAsync();
        Assert.Single(linked);
        Assert.Contains(linked[0], new[] { StoreA, StoreB });
    }

    private static MercadoPagoOAuthService CreateService(PosDbContext db, ITenantContext tenant)
    {
        var protector = new Mock<IStoreCredentialProtector>();
        protector
            .Setup(p => p.EncryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string value, CancellationToken _) => $"ENC:{value}");

        var settings = Options.Create(new MercadoPagoApplicationSettings
        {
            ClientId = "APP_ID_1054",
            ClientSecret = "APP_SECRET_1054",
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
