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
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    public async Task ManagerWithoutCanUseBilling_Put_403()
    {
        // AC-17: CanUseBilling is the server gate. Injected evaluator (production
        // presets never set CanUseBilling false).
        using var client = Client(NewFactory(seed: true, configureTestServices: services =>
        {
            services.RemoveAll<IStoreAccessEvaluator>();
            services.AddSingleton<IStoreAccessEvaluator>(new DenyBillingEvaluator());
        }));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/billing/receptor", DniBody())).StatusCode);
    }

    [Fact]
    public async Task ManagerOfOtherStore_DoesNotSeeOrMutateThisStoreProfile()
    {
        // The receptor route has no store id; JWT StoreId is the tenant. A manager of
        // store B must not read or overwrite store A's profile.
        using var clientA = Client(NewFactory(seed: true));
        Assert.Equal(HttpStatusCode.OK, (await clientA.PutAsJsonAsync("/api/billing/receptor", DniBody())).StatusCode);

        var storeB = Guid.Parse("974f00b1-0000-4000-8000-00000000000b");
        var managerB = Guid.Parse("974f00b2-0000-4000-8000-00000000000b");
        await new TestDataBuilder()
            .WithStore(storeB, "Receptor Store B", "2 Receptor St", "receptor-974-b")
            .WithUser(managerB, "receptorMgrB", "Test123!", "Receptor Manager B", UserRole.Manager, storeB)
            .SaveAsync(_fixture.ConnectionString);
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly, storeB);

        using var clientB = Client(NewFactory(seed: true), managerB, "Manager", storeB);
        var profileB = await clientB.GetFromJsonAsync<ReceptorProfileDto>("/api/billing/receptor");
        Assert.False(profileB!.IsComplete);
        Assert.True(string.IsNullOrEmpty(profileB.DocNro));

        var putB = await clientB.PutAsJsonAsync("/api/billing/receptor", new UpdateReceptorProfileRequest
        {
            Condition = ReceptorDocRules.ConsumidorFinal,
            DocNro = "23.456.789",
            Name = "Tienda B",
            Version = 0,
        });
        Assert.Equal(HttpStatusCode.OK, putB.StatusCode);

        await using var db = _fixture.CreateContext();
        var storeA = await db.Stores.AsNoTracking().SingleAsync(s => s.Id == StoreId);
        Assert.Equal("Ana Pérez", storeA.ReceptorName);
        Assert.Equal("12345678", storeA.ReceptorDocNro);
        var loadedB = await db.Stores.AsNoTracking().SingleAsync(s => s.Id == storeB);
        Assert.Equal("Tienda B", loadedB.ReceptorName);
        Assert.Equal("23456789", loadedB.ReceptorDocNro);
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
        Assert.True(profile.ReceptorRequeueEnabled);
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
    public async Task ValidSave_InWindowPromoted_OutOfWindowFlagged_SecondSavePromotesAgain()
    {
        var inside = await SeedNeedsReceptorHookAsync("pay-974f-in", DateTime.UtcNow.AddDays(-2));
        var outside = await SeedNeedsReceptorHookAsync("pay-974f-out", DateTime.UtcNow.AddDays(-40));
        using var client = Client(NewFactory(seed: true));
        var before = await client.GetFromJsonAsync<ReceptorProfileDto>("/api/billing/receptor");
        Assert.True(before!.HasPendingReceptorFailure);

        var put = await client.PutAsJsonAsync("/api/billing/receptor", DniBody());
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = await put.Content.ReadFromJsonAsync<ReceptorProfileDto>();
        Assert.True(saved!.ReceptorRequeueEnabled);
        // Designer N1: an OUTSIDE_CBTEFCH_WINDOW hook stays parked, but HasPending
        // only counts RECEIVER_CUIT_MISSING, so a complete save clears fail-closed.
        Assert.False(saved.HasPendingReceptorFailure);

        var promoted = await LoadHookAsync(inside);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, promoted.Status);
        Assert.Null(promoted.LastErrorCode);
        Assert.NotNull(promoted.ReceptorRequeuedAt);
        Assert.True(promoted.UpdatedAt <= DateTime.UtcNow.AddSeconds(5));

        var flagged = await LoadHookAsync(outside);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, flagged.Status);
        Assert.Equal(ReceptorProfileService.ManualReviewErrorCode, flagged.LastErrorCode);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, flagged.LastErrorCode);
        Assert.NotNull(flagged.ReceptorRequeuedAt);

        // Promotion is repeatable: a later NeedsReceptor (not Failed) is promoted again.
        await using (var db = _fixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"SubscriptionInvoiceHooks\" SET \"Status\" = 3, \"LastErrorCode\" = 'RECEIVER_CUIT_MISSING' WHERE \"Id\" = {0}",
                inside);
        }
        var second = await client.PutAsJsonAsync("/api/billing/receptor", DniBody(version: 1));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var again = await LoadHookAsync(inside);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, again.Status);
        Assert.Null(again.LastErrorCode);
    }

    private WebApplicationFactory<Program> NewFactory(
        bool seed,
        bool subscriptionsEnabled = true,
        Action<IServiceCollection>? configureTestServices = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["Billing:SubscriptionsEnabled"] = subscriptionsEnabled ? "true" : "false",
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
        var factory = new IntegrationTestFactory(
            _fixture.ConnectionString, extraConfig: config, configureTestServices: configureTestServices);
        _factories.Add(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var cache = scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>();
            cache.Invalidate(StoreId);
        }
        return factory;
    }

    private sealed class DenyBillingEvaluator : IStoreAccessEvaluator
    {
        public StoreAccessCapabilities Evaluate(StoreSubscriptionView sub, DateTime utcNow) =>
            StoreAccessCapabilities.Full() with { CanUseBilling = false };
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

    private async Task<Guid> SeedNeedsReceptorHookAsync(string paymentId, DateTime createdAtUtc, Guid? storeId = null)
    {
        var sid = storeId ?? StoreId;
        await using var db = _fixture.CreateContext();
        var subscriptionId = await db.StoreSubscriptions.Where(s => s.StoreId == sid).Select(s => s.Id).SingleAsync();
        var hook = SubscriptionInvoiceHook.CreatePending(sid, subscriptionId, paymentId, 19999m, createdAtUtc);
        hook.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, createdAtUtc);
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

    private async Task SeedSubscriptionAsync(SubscriptionStatus status, Guid? storeId = null)
    {
        await using var db = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        var sid = storeId ?? StoreId;
        var sub = StoreSubscription.CreateTrial(sid, now, SubscriptionPlan.SeedIds.B0);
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

    private static HttpClient Client(
        WebApplicationFactory<Program> factory,
        Guid? userId = null,
        string role = "Manager",
        Guid? storeId = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(storeId ?? StoreId, userId ?? ManagerId, role));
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
