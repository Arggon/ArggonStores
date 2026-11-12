using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Billing;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>#973 S3a Security P2-4 — POST preapproval/start is per-store rate limited.</summary>
public class BillingPreapprovalRateLimitTests
    : IClassFixture<PostgreSqlDatabaseFixture<BillingPreapprovalRateLimitTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("97330011-0000-4000-8000-000000000011");
    private static readonly Guid ManagerId = Guid.Parse("97330012-0000-4000-8000-000000000012");

    private readonly PostgreSqlDatabaseFixture<BillingPreapprovalRateLimitTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;
    private FakePlatformMercadoPagoClient _fakeMp = null!;

    public BillingPreapprovalRateLimitTests(PostgreSqlDatabaseFixture<BillingPreapprovalRateLimitTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "S3a RL Store", "2 Preapproval St", "s3a-973-rl")
            .WithUser(ManagerId, "s3aRlMgr", "Test123!", "S3a RL Manager", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);

        await using (var context = _fixture.CreateContext())
        {
            if (!await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            {
                context.SubscriptionPlans.Add(SubscriptionPlan.Create(
                    SubscriptionPlan.SeedIds.B0,
                    "B0",
                    "Emprendedor",
                    19999.00m,
                    0m,
                    1_500_001m,
                    isSelfServe: true,
                    DateTime.UtcNow));
                await context.SaveChangesAsync();
            }
        }

        // #1269: a startable store needs a complete receptor (the handler refuses otherwise).
        await SeedCompleteReceptorAsync();

        _fakeMp = new FakePlatformMercadoPagoClient();
        _factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
                ["PlatformMercadoPago:AccessToken"] = "APP_USR-test-platform-token",
                ["PlatformMercadoPago:WebhookSecret"] = "test-platform-webhook-secret",
                ["Cors:AllowAnyOrigin"] = "true",
                ["RateLimiting:BillingPreapproval:PermitLimit"] = "2",
                ["RateLimiting:BillingPreapproval:WindowMinutes"] = "15",
                // #1269: fixture condition table so the receptor resolves as complete.
                ["Billing:Receptor:ConditionSeed:0:Key"] = ReceptorDocRules.ConsumidorFinal,
                ["Billing:Receptor:ConditionSeed:0:CondicionIvaReceptorId"] = "94",
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformMercadoPagoClient>();
                services.AddSingleton<IPlatformMercadoPagoClient>(_fakeMp);
            });

        await SeedFreshSubscriptionAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task ThirdStartWithinWindow_Returns429()
    {
        using var client = AuthedClient();

        // First start links the preapproval (200). Clear link between attempts so the
        // handler does not 409 — we are measuring the rate limiter, not the link guard.
        var first = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await ClearPreapprovalLinkAsync();

        var second = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        await ClearPreapprovalLinkAsync();

        var third = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.True(third.Headers.Contains("Retry-After"));
    }

    /// <summary>#1269: complete receptor profile (Consumidor final → DNI 96).</summary>
    private async Task SeedCompleteReceptorAsync()
    {
        await using var db = _fixture.CreateContext();
        var store = await db.Stores.SingleAsync(s => s.Id == StoreId);
        store.SetReceptorProfile(
            ReceptorDocRules.ConsumidorFinal,
            condicionIvaId: 94,
            docTipo: ReceptorDocRules.DocTipoDni,
            docNro: "12345678",
            name: "Ana Pérez",
            utcNow: DateTime.UtcNow);
        await db.SaveChangesAsync();
    }

    private async Task SeedFreshSubscriptionAsync()
    {
        await using var db = _fixture.CreateContext();
        var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
        if (existing is not null)
            db.StoreSubscriptions.Remove(existing);
        await db.SaveChangesAsync();

        var sub = StoreSubscription.CreateTrial(StoreId, DateTime.UtcNow, SubscriptionPlan.SeedIds.B0);
        // #1103: mid-trial start is blocked; this suite measures the rate limiter on a startable status.
        SetProp(sub, nameof(StoreSubscription.Status), SubscriptionStatus.ReadOnly);
        db.StoreSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private async Task ClearPreapprovalLinkAsync()
    {
        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var prop = typeof(StoreSubscription).GetProperty(
            nameof(StoreSubscription.MpPreapprovalId),
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MpPreapprovalId");
        prop.SetValue(sub, null);
        await db.SaveChangesAsync();
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
    }

    private HttpClient AuthedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        return client;
    }

    private static string GenerateTestToken(Guid storeId, Guid userId, string role)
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
