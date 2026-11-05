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
/// #1207 Legal: Cancelled stores (and MissingSubscription) can still list/download
/// constancias when ConstanciaViewEnabled is on — CanUseBilling stays true.
/// </summary>
public class SubscriptionConstanciaAccessAfterCancelTests
    : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionConstanciaAccessAfterCancelTests>>, IAsyncLifetime
{
    private static readonly Guid CancelledStoreId = Guid.Parse("12070001-0000-4000-8000-000000000001");
    private static readonly Guid CancelledManagerId = Guid.Parse("12070002-0000-4000-8000-000000000002");
    private static readonly Guid MissingStoreId = Guid.Parse("12070005-0000-4000-8000-000000000005");
    private static readonly Guid MissingManagerId = Guid.Parse("12070006-0000-4000-8000-000000000006");

    private readonly PostgreSqlDatabaseFixture<SubscriptionConstanciaAccessAfterCancelTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;
    private Guid _cancelledConstanciaId;
    private const string CancelledTramite = "BAJA-1207-CANCELLED";

    public SubscriptionConstanciaAccessAfterCancelTests(
        PostgreSqlDatabaseFixture<SubscriptionConstanciaAccessAfterCancelTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();

        await new TestDataBuilder()
            .WithStore(CancelledStoreId, "Cancel Store", "1 C", "c1207-c")
            .WithUser(CancelledManagerId, "c1207mgr", "Test123!", "Cancel Manager", UserRole.Manager, CancelledStoreId)
            .WithStore(MissingStoreId, "Missing Sub Store", "3 C", "c1207-m")
            .WithUser(MissingManagerId, "c1207miss", "Test123!", "Missing Manager", UserRole.Manager, MissingStoreId)
            .SaveAsync(_fixture.ConnectionString);

        await EnsurePlanAsync();

        var now = DateTime.Parse("2026-11-05T15:00:00Z").ToUniversalTime();
        await using (var db = _fixture.CreateContext())
        {
            var sub = StoreSubscription.CreateTrial(CancelledStoreId, now.AddDays(-30), SubscriptionPlan.SeedIds.B0);
            _ = sub.ActivateFromTrialWithPeriod(now.AddDays(-20), now.AddDays(-20), now.AddDays(-20).AddMonths(1));
            _ = sub.CancelByBaja(now.AddDays(-1));
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();

            var req = SubscriptionCancellationRequest.Create(
                CancelledStoreId, sub.Id, SubscriptionCancelReasons.Baja, CancelledTramite,
                now.AddDays(-1), null, null, null);
            db.SubscriptionCancellationRequests.Add(req);
            await db.SaveChangesAsync();

            var body =
                ConstanciaTemplateKeys.EmbedMarker(SubscriptionConstancia.PlaceholderTemplateKey)
                + "\ntramiteId=" + CancelledTramite
                + "\nEmisión de esta constancia | 05/11/2026 12:00 (hora Argentina)";
            var c = SubscriptionConstancia.Create(
                CancelledStoreId, sub.Id, req.Id, SubscriptionCancelReasons.Baja, CancelledTramite,
                requestedAtUtc: now.AddDays(-1),
                contentBody: body,
                templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: now.AddDays(-1),
                decidedAtUtc: now.AddDays(-1),
                effectiveAtUtc: now.AddDays(-1));
            db.SubscriptionConstancias.Add(c);
            await db.SaveChangesAsync();
            _cancelledConstanciaId = c.Id;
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
    public async Task CancelledStore_CanListAndDownloadConstancia_AsPdf()
    {
        Invalidate(CancelledStoreId);
        using var client = AuthedClient(CancelledStoreId, CancelledManagerId);

        var list = await client.GetAsync("/api/billing/subscription/constancias");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var json = await list.Content.ReadAsStringAsync();
        Assert.Contains(CancelledTramite, json, StringComparison.Ordinal);
        Assert.Contains(_cancelledConstanciaId.ToString("D"), json, StringComparison.OrdinalIgnoreCase);

        var dl = await client.GetAsync(
            $"/api/billing/subscription/constancias/{_cancelledConstanciaId:D}/download");
        Assert.Equal(HttpStatusCode.OK, dl.StatusCode);
        Assert.Equal("application/pdf", dl.Content.Headers.ContentType?.MediaType);
        var bytes = await dl.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 4);
        Assert.Equal((byte)'%', bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'D', bytes[2]);
        Assert.Equal((byte)'F', bytes[3]);
    }

    [Fact]
    public async Task MissingSubscription_CanListConstancias_EmptyOkNot403()
    {
        Invalidate(MissingStoreId);
        using var client = AuthedClient(MissingStoreId, MissingManagerId);

        var list = await client.GetAsync("/api/billing/subscription/constancias");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, list.StatusCode);
        var json = await list.Content.ReadAsStringAsync();
        Assert.True(json.TrimStart().StartsWith('['));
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
