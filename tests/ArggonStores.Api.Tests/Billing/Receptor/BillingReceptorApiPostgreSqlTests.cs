using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Shared.Billing;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #974 receptor HTTP + PostgreSQL (task-974-receptor-doc-required, Designer SPEC AC-17, AC-21,
/// AC-23, AC-24): Manager-only + CanUseBilling gate, fail-closed empty seed, no IDs in JSON,
/// optimistic concurrency and the once-only re-queue SQL guards.
/// </summary>
public class BillingReceptorApiPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<BillingReceptorApiPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974f0001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("974f0002-0000-4000-8000-000000000002");
    private static readonly Guid CashierId = Guid.Parse("974f0003-0000-4000-8000-000000000003");

    private readonly PostgreSqlDatabaseFixture<BillingReceptorApiPostgreSqlTests> _fixture;
    private readonly List<WebApplicationFactory<Program>> _factories = [];

    public BillingReceptorApiPostgreSqlTests(PostgreSqlDatabaseFixture<BillingReceptorApiPostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Receptor Store", "1 Receptor St", "receptor-974")
            .WithUser(ManagerId, "receptorMgr", "Test123!", "Receptor Manager", UserRole.Manager, StoreId)
            .WithCashier(CashierId, StoreId, "receptorCashier")
            .SaveAsync(_fixture.ConnectionString);
        await SeedB0PlanAsync();
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
    }

    public async Task DisposeAsync()
    {
        foreach (var factory in _factories)
            await factory.DisposeAsync();
    }

    [Fact]
    public async Task Cashier_Put_403_And_Get_403()
    {
        // AC-17: the server refuses PUT for non-Managers; the UI is not the gate.
        using var client = Client(NewFactory(seed: true), CashierId, "Cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/billing/receptor", DniBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/billing/receptor")).StatusCode);
    }

    [Fact]
    public async Task SubscriptionsFlagOff_404()
    {
        using var client = Client(NewFactory(seed: true, subscriptionsEnabled: false));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/billing/receptor")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/billing/receptor/condition-options")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/billing/receptor", DniBody())).StatusCode);
    }

    [Fact]
    public async Task DefaultConfig_EmptySeed_EmptyOptions_SaveRejected_FailClosed()
    {
        // AC-21: the shipped default (no contador-signed seed) serves [] and blocks saving.
        using var client = Client(NewFactory(seed: false));

        var options = await client.GetFromJsonAsync<ReceptorConditionOptionsDto>("/api/billing/receptor/condition-options");
        Assert.NotNull(options);
        Assert.Empty(options!.Options);
        Assert.Null(options.DefaultCondition);

        var put = await client.PutAsJsonAsync("/api/billing/receptor", DniBody());
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        Assert.True((await ErrorsAsync(put)).ContainsKey(ReceptorProfileErrorFields.Condition));

        var profile = await client.GetFromJsonAsync<ReceptorProfileDto>("/api/billing/receptor");
        Assert.False(profile!.IsComplete);
        Assert.False(profile.ReceptorRequeueEnabled);
    }

    [Fact]
    public async Task ReadOnlyStore_ManagerCanSave_CanUseBillingNotCatalog()
    {
        // AC-14 (server side): a ReadOnly store (CanMutateCatalog=false, CanUseBilling=true) can save.
        using var client = Client(NewFactory(seed: true));
        var put = await client.PutAsJsonAsync("/api/billing/receptor", DniBody());
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = await put.Content.ReadFromJsonAsync<ReceptorProfileDto>();
        Assert.True(saved!.IsComplete);
        Assert.Equal("12345678", saved.DocNro);
        Assert.Equal("DNI", saved.DocTipoLabel);
        Assert.Equal(1, saved.Version);

        // Stale version → 409.
        var stale = await client.PutAsJsonAsync("/api/billing/receptor", DniBody(version: 0));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        await using var db = _fixture.CreateContext();
        var store = await db.Stores.AsNoTracking().SingleAsync(s => s.Id == StoreId);
        Assert.Equal(ReceptorDocRules.ConsumidorFinal, store.ReceptorConditionKey);
        Assert.Equal(94, store.ReceptorCondicionIvaId);
        Assert.Equal(96, store.ReceptorDocTipo);
        Assert.Equal("Ana Pérez", store.ReceptorName);
        Assert.Equal(1, store.ReceptorProfileVersion);
        // The ticket fiscal data is never rewritten by the receptor profile.
        Assert.Null(store.Cuit);
    }

    [Fact]
    public async Task InvalidCuitCheckDigit_400_WithDocNroField()
    {
        using var client = Client(NewFactory(seed: true));
        var put = await client.PutAsJsonAsync("/api/billing/receptor", new UpdateReceptorProfileRequest
        {
            Condition = ReceptorDocRules.Monotributo,
            DocNro = "20-12345678-0",
            Name = "Kiosco SA",
        });
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var errors = await ErrorsAsync(put);
        Assert.True(errors.ContainsKey(ReceptorProfileErrorFields.DocNro));
    }

    [Fact]
    public async Task Json_NeverContainsConditionIds()
    {
        // AC-23 over the wire (fixture IDs 91..94).
        using var client = Client(NewFactory(seed: true));
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/billing/receptor", DniBody())).StatusCode);
        var optionsJson = await client.GetStringAsync("/api/billing/receptor/condition-options");
        var profileJson = await client.GetStringAsync("/api/billing/receptor");
        foreach (var json in new[] { optionsJson, profileJson })
        {
            Assert.DoesNotContain("condicionIva", json, StringComparison.OrdinalIgnoreCase);
            foreach (var id in new[] { ":91", ":92", ":93", ":94" })
                Assert.DoesNotContain(id, json, StringComparison.Ordinal);
        }
        Assert.Contains("\"Consumidor final\"", optionsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequeueOff_FailedHookStays_FailureReported()
    {
        var hookId = await SeedFailedHookAsync("pay-974f-off", DateTime.UtcNow.AddDays(-1));
        using var client = Client(NewFactory(seed: true));

        var before = await client.GetFromJsonAsync<ReceptorProfileDto>("/api/billing/receptor");
        Assert.True(before!.HasPendingReceptorFailure);

        var put = await client.PutAsJsonAsync("/api/billing/receptor", DniBody());
        var saved = await put.Content.ReadFromJsonAsync<ReceptorProfileDto>();
        Assert.False(saved!.ReceptorRequeueEnabled);
        Assert.True(saved.HasPendingReceptorFailure);

        var hook = await LoadHookAsync(hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, hook.Status);
        Assert.Null(hook.ReceptorRequeuedAt);
    }

    [Fact]
    public async Task RequeueOn_InWindowOnce_OutOfWindowManualReview_Idempotent()
    {
        var inside = await SeedFailedHookAsync("pay-974f-in", DateTime.UtcNow.AddDays(-2));
        var outside = await SeedFailedHookAsync("pay-974f-out", DateTime.UtcNow.AddDays(-40));
        using var client = Client(NewFactory(seed: true, requeue: true));

        var put = await client.PutAsJsonAsync("/api/billing/receptor", DniBody());
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = await put.Content.ReadFromJsonAsync<ReceptorProfileDto>();
        Assert.True(saved!.ReceptorRequeueEnabled);
        Assert.False(saved.HasPendingReceptorFailure);

        var requeued = await LoadHookAsync(inside);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, requeued.Status);
        Assert.Null(requeued.LastErrorCode);
        Assert.NotNull(requeued.ReceptorRequeuedAt);
        Assert.True(requeued.UpdatedAt <= DateTime.UtcNow.AddSeconds(5)); // claimable now

        var flagged = await LoadHookAsync(outside);
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, flagged.Status);
        Assert.Equal(ReceptorProfileService.ManualReviewErrorCode, flagged.LastErrorCode);
        Assert.NotNull(flagged.ReceptorRequeuedAt);

        // Worker fails it again for the receptor → a second save never re-queues it (once per hook).
        await using (var db = _fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"SubscriptionInvoiceHooks\" SET \"Status\" = 2, \"LastErrorCode\" = 'RECEIVER_CUIT_MISSING' WHERE \"Id\" = {0}",
                inside);
        }
        var second = await client.PutAsJsonAsync("/api/billing/receptor", DniBody(version: 1));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var again = await LoadHookAsync(inside);
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, again.Status);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, again.LastErrorCode);
    }

    private WebApplicationFactory<Program> NewFactory(bool seed, bool requeue = false, bool subscriptionsEnabled = true)
    {
        var config = new Dictionary<string, string?>
        {
            ["Billing:SubscriptionsEnabled"] = subscriptionsEnabled ? "true" : "false",
            ["Billing:Receptor:RequeueEnabled"] = requeue ? "true" : "false",
        };
        if (seed)
        {
            var i = 0;
            foreach (var entry in ReceptorProfileServiceTests.FixtureSeed())
            {
                config[$"Billing:Receptor:ConditionSeed:{i}:Key"] = entry.Key;
                config[$"Billing:Receptor:ConditionSeed:{i}:CondicionIvaReceptorId"] =
                    entry.CondicionIvaReceptorId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                i++;
            }
        }
        var factory = new IntegrationTestFactory(_fixture.ConnectionString, extraConfig: config);
        _factories.Add(factory);
        using (var scope = factory.Services.CreateScope())
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
        return factory;
    }

    private static UpdateReceptorProfileRequest DniBody(int version = 0) => new()
    {
        Condition = ReceptorDocRules.ConsumidorFinal,
        DocNro = "12.345.678",
        Name = "Ana Pérez",
        Version = version,
    };

    private static async Task<Dictionary<string, JsonElement>> ErrorsAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
    }

    private async Task<Guid> SeedFailedHookAsync(string paymentId, DateTime createdAtUtc)
    {
        await using var db = _fixture.CreateContext();
        var subscriptionId = await db.StoreSubscriptions.Where(s => s.StoreId == StoreId).Select(s => s.Id).SingleAsync();
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscriptionId, paymentId, 19999m, createdAtUtc);
        hook.MarkFailed(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, createdAtUtc);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task<SubscriptionInvoiceHook> LoadHookAsync(Guid hookId)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-verify-receptor-requeue"))
        {
            return await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        }
    }

    private async Task SeedB0PlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m, isSelfServe: true, DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private async Task SeedSubscriptionAsync(SubscriptionStatus status)
    {
        await using var db = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var sub = StoreSubscription.CreateTrial(StoreId, now, SubscriptionPlan.SeedIds.B0);
        SetProp(sub, nameof(StoreSubscription.Status), status);
        SetProp(sub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);
        SetProp(sub, nameof(StoreSubscription.GraceStartedAt), now);
        db.StoreSubscriptions.Add(sub);
        await db.SaveChangesAsync();
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory, Guid? userId = null, string role = "Manager")
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, userId ?? ManagerId, role));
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
