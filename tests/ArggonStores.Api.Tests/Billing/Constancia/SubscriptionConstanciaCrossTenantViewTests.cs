using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// Security #1215 P3: store B cannot Get or download store A's constancia (HTTP).
/// </summary>
public class SubscriptionConstanciaCrossTenantViewTests
    : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionConstanciaCrossTenantViewTests>>, IAsyncLifetime
{
    private static readonly Guid StoreA = Guid.Parse("1215000a-0000-4000-8000-00000000000a");
    private static readonly Guid ManagerA = Guid.Parse("1215000a-0000-4000-8000-0000000000aa");
    private static readonly Guid StoreB = Guid.Parse("1215000b-0000-4000-8000-00000000000b");
    private static readonly Guid ManagerB = Guid.Parse("1215000b-0000-4000-8000-0000000000bb");

    private readonly PostgreSqlDatabaseFixture<SubscriptionConstanciaCrossTenantViewTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;
    private Guid _constanciaAId;
    private const string TramiteA = "BAJA-1215-STORE-A";

    public SubscriptionConstanciaCrossTenantViewTests(
        PostgreSqlDatabaseFixture<SubscriptionConstanciaCrossTenantViewTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreA, "Store A", "1 A", "c1215-a")
            .WithUser(ManagerA, "c1215a", "Test123!", "Manager A", UserRole.Manager, StoreA)
            .WithStore(StoreB, "Store B", "1 B", "c1215-b")
            .WithUser(ManagerB, "c1215b", "Test123!", "Manager B", UserRole.Manager, StoreB)
            .SaveAsync(_fixture.ConnectionString);

        await EnsurePlanAsync();
        var now = DateTime.Parse("2026-11-05T15:00:00Z").ToUniversalTime();
        await using (var db = _fixture.CreateContext())
        {
            var sub = StoreSubscription.CreateTrial(StoreA, now.AddDays(-30), SubscriptionPlan.SeedIds.B0);
            _ = sub.ActivateFromTrialWithPeriod(now.AddDays(-20), now.AddDays(-20), now.AddDays(-20).AddMonths(1));
            _ = sub.CancelByBaja(now.AddDays(-1));
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var req = SubscriptionCancellationRequest.Create(
                StoreA, sub.Id, SubscriptionCancelReasons.Baja, TramiteA,
                now.AddDays(-1), null, null, null);
            db.SubscriptionCancellationRequests.Add(req);
            await db.SaveChangesAsync();

            var body =
                ConstanciaTemplateKeys.EmbedMarker(SubscriptionConstancia.PlaceholderTemplateKey)
                + "\ntramiteId=" + TramiteA
                + "\nsecret-for-store-a";
            var c = SubscriptionConstancia.Create(
                StoreA, sub.Id, req.Id, SubscriptionCancelReasons.Baja, TramiteA,
                requestedAtUtc: now.AddDays(-1),
                contentBody: body,
                templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: now.AddDays(-1));
            db.SubscriptionConstancias.Add(c);
            await db.SaveChangesAsync();
            _constanciaAId = c.Id;

            // Store B also cancelled so CanUseBilling is true (same caps).
            var subB = StoreSubscription.CreateTrial(StoreB, now.AddDays(-30), SubscriptionPlan.SeedIds.B0);
            _ = subB.ActivateFromTrialWithPeriod(now.AddDays(-20), now.AddDays(-20), now.AddDays(-20).AddMonths(1));
            _ = subB.CancelByBaja(now.AddDays(-1));
            db.StoreSubscriptions.Add(subB);
            await db.SaveChangesAsync();
        }

        _factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
                ["Billing:ConstanciaViewEnabled"] = "true",
            });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task StoreB_CannotGetOrDownload_StoreA_Constancia()
    {
        Invalidate(StoreA);
        Invalidate(StoreB);

        using var clientA = AuthedClient(StoreA, ManagerA);
        var own = await clientA.GetAsync($"/api/billing/subscription/constancias/{_constanciaAId:D}");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        var ownBody = await own.Content.ReadAsStringAsync();
        Assert.Contains(TramiteA, ownBody, StringComparison.Ordinal);
        Assert.Contains("secret-for-store-a", ownBody, StringComparison.Ordinal);

        using var clientB = AuthedClient(StoreB, ManagerB);
        var get = await clientB.GetAsync($"/api/billing/subscription/constancias/{_constanciaAId:D}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        var getBody = await get.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-for-store-a", getBody, StringComparison.Ordinal);
        Assert.DoesNotContain(TramiteA, getBody, StringComparison.Ordinal);

        var dl = await clientB.GetAsync(
            $"/api/billing/subscription/constancias/{_constanciaAId:D}/download");
        Assert.Equal(HttpStatusCode.NotFound, dl.StatusCode);
        var dlBytes = await dl.Content.ReadAsByteArrayAsync();
        // 404 body may be ProblemDetails JSON; must not be a PDF.
        Assert.False(
            dlBytes.Length >= 4
            && dlBytes[0] == (byte)'%'
            && dlBytes[1] == (byte)'P'
            && dlBytes[2] == (byte)'D'
            && dlBytes[3] == (byte)'F');
        Assert.NotEqual("application/pdf", dl.Content.Headers.ContentType?.MediaType);
    }

    private void Invalidate(Guid storeId)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(storeId);
    }

    private async Task EnsurePlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m,
            isSelfServe: true, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private HttpClient AuthedClient(Guid storeId, Guid userId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(storeId, userId));
        return client;
    }

    private static string GenerateTestToken(Guid storeId, Guid userId)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString()),
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, "Manager"),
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
