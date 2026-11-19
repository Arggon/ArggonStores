using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing;

/// <summary>#973 Slice 4 gap clocks + reminder stubs + S2 gate after ReadOnly.</summary>
public class TrialLifecycleGapTests : IClassFixture<PostgreSqlDatabaseFixture<TrialLifecycleGapTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("97340001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("97340002-0000-4000-8000-000000000002");
    private static readonly Guid CategoryId = Guid.Parse("97340003-0000-4000-8000-000000000003");
    private static readonly Guid ProductId = Guid.Parse("97340004-0000-4000-8000-000000000004");

    private readonly PostgreSqlDatabaseFixture<TrialLifecycleGapTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;

    public TrialLifecycleGapTests(PostgreSqlDatabaseFixture<TrialLifecycleGapTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Gap Store", "1 Gap St", "gap-973-s4")
            .WithUser(ManagerId, "gapMgr", "Test123!", "Gap Manager", UserRole.Manager, StoreId)
            .WithCategory(CategoryId, "Gap Cat", ownerStoreId: StoreId)
            .WithProduct(ProductId, "GAP-001", "Gap Product", UnitType.Unit, 0.21m, CategoryId, ownerStoreId: StoreId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 10)
            .WithPrice(StoreId, ProductId, 100m)
            .SaveAsync(_fixture.ConnectionString);

        await SeedB0PlanAsync();

        _factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "true",
                    });
                });
            }));
    }

    public Task DisposeAsync() => Task.CompletedTask;
    [Theory]
    [InlineData(6, SubscriptionStatus.AwaitingPaymentMethod, SubscriptionAccessMode.EndOfTrialGrace)]
    [InlineData(7, SubscriptionStatus.ReadOnly, null)]
    public async Task T_gap_1_TrialPath_ReadOnly_InclusiveDayBoundary(
        int daysAfterGrace, SubscriptionStatus expectedStatus, SubscriptionAccessMode? expectedAccess)
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var sub = await SeedTrialAsync(trialStart);
        // Force end-of-trial awaiting with GraceStartedAt = TrialEndsAt.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-gap-seed"))
            {
                var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
                var tracked = await db.StoreSubscriptions.SingleAsync(s => s.Id == sub.Id);
                tracked.EnterAwaitingPaymentMethodEndOfTrial(tracked.TrialEndsAt);
                await db.SaveChangesAsync();
            }
        }

        var grace = trialStart.AddMonths(3);
        var now = grace.AddDays(daysAfterGrace);
        await ProcessAsync(now);

        var after = await LoadAsync();
        Assert.Equal(expectedStatus, after.Status);
        Assert.Equal(expectedAccess, after.AccessMode);
    }

    [Theory]
    [InlineData(13, SubscriptionStatus.ReadOnly)]
    [InlineData(14, SubscriptionStatus.Suspended)]
    public async Task T_gap_2_TrialPath_Suspend_InclusiveDayBoundary(int daysAfterGrace, SubscriptionStatus expected)
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-gap-seed"))
            {
                var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
                var tracked = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                tracked.EnterAwaitingPaymentMethodEndOfTrial(tracked.TrialEndsAt);
                tracked.EnterReadOnly(tracked.TrialEndsAt.AddDays(7));
                await db.SaveChangesAsync();
            }
        }

        var now = trialStart.AddMonths(3).AddDays(daysAfterGrace);
        await ProcessAsync(now);
        Assert.Equal(expected, (await LoadAsync()).Status);
    }

    [Theory]
    [InlineData(89, SubscriptionStatus.Suspended)]
    [InlineData(90, SubscriptionStatus.Cancelled)]
    public async Task T_gap_3_TrialPath_Retention_InclusiveDayBoundary_FromSuspendedSince(
        int daysAfterSuspend, SubscriptionStatus expected)
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        DateTime suspendedAt;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-gap-seed"))
            {
                var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
                var tracked = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                tracked.EnterAwaitingPaymentMethodEndOfTrial(tracked.TrialEndsAt);
                tracked.EnterReadOnly(tracked.TrialEndsAt.AddDays(7));
                suspendedAt = tracked.TrialEndsAt.AddDays(14);
                tracked.EnterSuspended(suspendedAt);
                await db.SaveChangesAsync();
            }
        }

        // Retention = SuspendedSince + 90 (not GraceStartedAt + 90).
        var now = suspendedAt.AddDays(daysAfterSuspend);
        await ProcessAsync(now);
        var after = await LoadAsync();
        Assert.Equal(expected, after.Status);
        Assert.Equal(SubscriptionGraceKind.EndOfTrial, after.GraceKind);
        if (expected == SubscriptionStatus.Cancelled)
            Assert.Equal(SubscriptionCancelReasons.RetentionElapsed, after.CancelReason);
    }

    [Fact]
    public async Task T_gap_4_IdempotentRerun_NoDuplicateEvents()
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        var now = trialStart.AddMonths(3).AddDays(7);
        await ProcessAsync(now);
        await ProcessAsync(now);
        await ProcessAsync(now);

        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-assert"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var events = await db.StoreSubscriptionEvents.AsNoTracking()
                .Where(e => e.StoreId == StoreId)
                .ToListAsync();
            Assert.Equal(1, events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.TrialEndedAwaiting));
            Assert.Equal(1, events.Count(e => e.Reason == StoreSubscriptionEvent.Reasons.EnteredReadOnly));
        }
        Assert.Equal(SubscriptionStatus.ReadOnly, (await LoadAsync()).Status);
    }

    [Fact]
    public async Task T_gap_5_AfterReadOnly_PutProduct_403_ThroughStoreAccessGate()
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        await ProcessAsync(trialStart.AddMonths(3).AddDays(7));
        Assert.Equal(SubscriptionStatus.ReadOnly, (await LoadAsync()).Status);

        using var client = AuthedClient();
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", new UpdateProductRequest
        {
            Barcode = "GAP-001",
            Name = "Gap Product Updated",
            CategoryId = CategoryId,
            UnitType = "Unit",
            TaxRate = 0.21m,
            Price = 100m,
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("store_access_denied", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task T_gap_6_TrialReminderStub_14d_EmitsOnce()
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        var trialEnds = trialStart.AddMonths(3);
        var now = trialEnds.AddDays(-14);
        await ProcessAsync(now);
        await ProcessAsync(now);

        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-assert"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var count = await db.StoreSubscriptionEvents.CountAsync(e =>
                e.StoreId == StoreId && e.Reason == StoreSubscriptionEvent.Reasons.TrialReminder14d);
            Assert.Equal(1, count);
        }
        Assert.Equal(SubscriptionStatus.Trial, (await LoadAsync()).Status);
    }

    [Theory]
    [InlineData(14, SubscriptionStatus.PastDue)]
    [InlineData(15, SubscriptionStatus.ReadOnly)]
    public async Task T_gap_pd1_PastDue_ReadOnly_InclusiveDayBoundary(int daysAfterGrace, SubscriptionStatus expected)
    {
        var grace = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedPastDueAsync(grace);
        await ProcessAsync(grace.AddDays(daysAfterGrace));
        Assert.Equal(expected, (await LoadAsync()).Status);
    }

    [Theory]
    [InlineData(29, SubscriptionStatus.ReadOnly)]
    [InlineData(30, SubscriptionStatus.Suspended)]
    public async Task T_gap_pd1_PastDue_Suspend_InclusiveDayBoundary(int daysAfterGrace, SubscriptionStatus expected)
    {
        var grace = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedPastDueAsync(grace);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-gap-seed"))
            {
                var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
                var tracked = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                tracked.EnterReadOnly(grace.AddDays(15));
                await db.SaveChangesAsync();
            }
        }

        await ProcessAsync(grace.AddDays(daysAfterGrace));
        Assert.Equal(expected, (await LoadAsync()).Status);
    }

    [Theory]
    [InlineData(89, SubscriptionStatus.Suspended)]
    [InlineData(90, SubscriptionStatus.Cancelled)]
    public async Task T_gap_pd1_PastDue_Retention_InclusiveDayBoundary_FromSuspendedSince(
        int daysAfterSuspend, SubscriptionStatus expected)
    {
        var grace = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedPastDueAsync(grace);
        DateTime suspendedAt;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using (tenant.RunAs(StoreId, "test-gap-seed"))
            {
                var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
                var tracked = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
                tracked.EnterReadOnly(grace.AddDays(15));
                suspendedAt = grace.AddDays(30);
                tracked.EnterSuspended(suspendedAt);
                await db.SaveChangesAsync();
            }
        }

        await ProcessAsync(suspendedAt.AddDays(daysAfterSuspend));
        var after = await LoadAsync();
        Assert.Equal(expected, after.Status);
        Assert.Equal(SubscriptionGraceKind.PastDue, after.GraceKind);
        if (expected == SubscriptionStatus.Cancelled)
            Assert.Equal(SubscriptionCancelReasons.RetentionElapsed, after.CancelReason);
    }

    [Fact]
    public async Task T_gap_sweep_TwoStores_BothProcessed_ViaTimeProvider()
    {
        var storeB = Guid.Parse("97340011-0000-4000-8000-000000000011");
        var managerB = Guid.Parse("97340012-0000-4000-8000-000000000012");
        await new TestDataBuilder()
            .WithStore(storeB, "Gap Store B", "2 Gap St", "gap-973-s4-b")
            .WithUser(managerB, "gapMgrB", "Test123!", "Gap Manager B", UserRole.Manager, storeB)
            .SaveAsync(_fixture.ConnectionString);

        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await SeedTrialAsync(trialStart);
        await SeedTrialForStoreAsync(storeB, trialStart);

        var tick = trialStart.AddMonths(3).AddDays(7);
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(tick, TimeSpan.Zero));
        var logger = _factory.Services.GetRequiredService<ILogger<ArggonStores.Api.Services.TrialLifecycleGapService>>();
        var service = new ArggonStores.Api.Services.TrialLifecycleGapService(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            logger,
            initialDelay: TimeSpan.Zero,
            period: TimeSpan.FromHours(1),
            timeProvider: fakeTime);

        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.ReadOnly, (await LoadAsync()).Status);
        Assert.Equal(SubscriptionStatus.ReadOnly, (await LoadForStoreAsync(storeB)).Status);
        Assert.Equal(SubscriptionGraceKind.EndOfTrial, (await LoadAsync()).GraceKind);
    }

    private async Task ProcessAsync(DateTime nowUtc)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-store"))
        {
            var processor = scope.ServiceProvider.GetRequiredService<ITrialLifecycleGapProcessor>();
            await processor.ProcessStoreAsync(StoreId, nowUtc);
        }
    }

    private async Task<StoreSubscription> LoadAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-load"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            return await db.StoreSubscriptions.AsNoTracking().SingleAsync(s => s.StoreId == StoreId);
        }
    }

    private async Task<StoreSubscription> SeedTrialAsync(DateTime trialStartUtc)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-seed"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
            if (existing is not null)
                db.StoreSubscriptions.Remove(existing);
            await db.SaveChangesAsync();

            var sub = StoreSubscription.CreateTrial(StoreId, trialStartUtc, SubscriptionPlan.SeedIds.B0);
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
            return sub;
        }
    }

    private async Task SeedPastDueAsync(DateTime graceStartedAt)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(StoreId, "test-gap-seed"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
            if (existing is not null)
                db.StoreSubscriptions.Remove(existing);
            await db.SaveChangesAsync();

            // Domain path: Trial → Active (test set) → EnterPastDue sets GraceKind=PastDue.
            var trialStart = graceStartedAt.AddMonths(-6);
            var sub = StoreSubscription.CreateTrial(StoreId, trialStart, SubscriptionPlan.SeedIds.B0);
            SetProp(sub, nameof(StoreSubscription.Status), SubscriptionStatus.Active);
            SetProp(sub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);
            sub.EnterPastDue(graceStartedAt, graceStartedAt);
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
        }
    }

    private async Task SeedTrialForStoreAsync(Guid storeId, DateTime trialStartUtc)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(storeId, "test-gap-seed"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == storeId);
            if (existing is not null)
                db.StoreSubscriptions.Remove(existing);
            await db.SaveChangesAsync();

            var sub = StoreSubscription.CreateTrial(storeId, trialStartUtc, SubscriptionPlan.SeedIds.B0);
            db.StoreSubscriptions.Add(sub);
            await db.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(storeId);
        }
    }

    private async Task<StoreSubscription> LoadForStoreAsync(Guid storeId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (tenant.RunAs(storeId, "test-gap-load"))
        {
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            return await db.StoreSubscriptions.AsNoTracking().SingleAsync(s => s.StoreId == storeId);
        }
    }

    private async Task SeedB0PlanAsync()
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

    private HttpClient AuthedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        return client;
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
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
