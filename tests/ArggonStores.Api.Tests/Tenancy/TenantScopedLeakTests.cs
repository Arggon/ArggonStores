using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Tenancy;

/// <summary>
/// Security P3 on #1038: runtime cross-store leak checks with store A set explicitly
/// (not the platform / TestingDefault). Store B rows must stay invisible.
/// </summary>
public class TenantScopedLeakTests : IClassFixture<PostgreSqlDatabaseFixture<TenantScopedLeakTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa10");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb10");
    private static readonly Guid CashierAId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc10");
    private static readonly Guid CashierBId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddd10");
    private static readonly Guid UserAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee10");
    private static readonly Guid UserBId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff10");

    private readonly PostgreSqlDatabaseFixture<TenantScopedLeakTests> _fixture;

    public TenantScopedLeakTests(PostgreSqlDatabaseFixture<TenantScopedLeakTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var ctx = _fixture.CreateContext();
        await SeedAsync(ctx);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AsStoreA_BillingTables_HideStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "leak-billing-a"))
        {
            Assert.Equal(1, await ctx.StoreSubscriptions.CountAsync());
            Assert.Equal(StoreAId, (await ctx.StoreSubscriptions.SingleAsync()).StoreId);

            Assert.Equal(1, await ctx.StoreSubscriptionEvents.CountAsync());
            Assert.Equal(StoreAId, (await ctx.StoreSubscriptionEvents.SingleAsync()).StoreId);

            Assert.Equal(1, await ctx.SubscriptionCharges.CountAsync());
            Assert.Equal(StoreAId, (await ctx.SubscriptionCharges.SingleAsync()).StoreId);

            Assert.Equal(1, await ctx.SubscriptionInvoiceHooks.CountAsync());
            Assert.Equal(StoreAId, (await ctx.SubscriptionInvoiceHooks.SingleAsync()).StoreId);

            Assert.Empty(await ctx.StoreSubscriptions.Where(s => s.StoreId == StoreBId).ToListAsync());
            Assert.Empty(await ctx.StoreSubscriptionEvents.Where(s => s.StoreId == StoreBId).ToListAsync());
            Assert.Empty(await ctx.SubscriptionCharges.Where(s => s.StoreId == StoreBId).ToListAsync());
            Assert.Empty(await ctx.SubscriptionInvoiceHooks.Where(s => s.StoreId == StoreBId).ToListAsync());
        }
    }

    [Fact]
    public async Task AsStoreA_CashShift_HidesStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "leak-cash-a"))
        {
            Assert.Equal(1, await ctx.CashShifts.CountAsync());
            Assert.Equal(StoreAId, (await ctx.CashShifts.SingleAsync()).StoreId);
            Assert.Empty(await ctx.CashShifts.Where(s => s.StoreId == StoreBId).ToListAsync());
        }
    }

    [Fact]
    public async Task AsStoreA_StoreCustomer_HidesStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "leak-customer-a"))
        {
            Assert.Equal(1, await ctx.StoreCustomers.CountAsync());
            Assert.Equal(StoreAId, (await ctx.StoreCustomers.SingleAsync()).StoreId);
            Assert.Empty(await ctx.StoreCustomers.Where(s => s.StoreId == StoreBId).ToListAsync());
        }
    }

    [Fact]
    public async Task AsStoreA_MerchantAgreementAcceptance_HidesStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "leak-maa-a"))
        {
            Assert.Equal(1, await ctx.MerchantAgreementAcceptances.CountAsync());
            Assert.Equal(StoreAId, (await ctx.MerchantAgreementAcceptances.SingleAsync()).StoreId);
            Assert.Empty(await ctx.MerchantAgreementAcceptances.Where(s => s.StoreId == StoreBId).ToListAsync());
        }
    }

    [Fact]
    public async Task AsStoreA_OrderAttentionHistory_HidesStoreB_Rows()
    {
        var tenant = NewTenant();
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreAId, "leak-attention-a"))
        {
            Assert.Equal(1, await ctx.OrderAttentionHistory.CountAsync());
            Assert.Equal(StoreAId, (await ctx.OrderAttentionHistory.SingleAsync()).StoreId);
            Assert.Empty(await ctx.OrderAttentionHistory.Where(s => s.StoreId == StoreBId).ToListAsync());
        }
    }

    private static TenantContext NewTenant() => new(NullLogger<TenantContext>.Instance);

    private static async Task SeedAsync(PosDbContext ctx)
    {
        var now = DateTime.UtcNow;
        ctx.Stores.AddRange(
            new Store(StoreAId, "Leak A", "1 A", null, null, null, null, null, null, "leak-a", now),
            new Store(StoreBId, "Leak B", "1 B", null, null, null, null, null, null, "leak-b", now));

        ctx.Users.AddRange(
            new User
            {
                Id = CashierAId,
                Username = "cashier-leak-a",
                PasswordHash = "x",
                FullName = "Cashier A",
                Role = UserRole.Cashier,
                StoreId = StoreAId,
                IsActive = true,
                CreatedAt = now
            },
            new User
            {
                Id = CashierBId,
                Username = "cashier-leak-b",
                PasswordHash = "x",
                FullName = "Cashier B",
                Role = UserRole.Cashier,
                StoreId = StoreBId,
                IsActive = true,
                CreatedAt = now
            },
            new User
            {
                Id = UserAId,
                Username = "mgr-leak-a",
                PasswordHash = "x",
                FullName = "Mgr A",
                Role = UserRole.Manager,
                StoreId = StoreAId,
                IsActive = true,
                CreatedAt = now
            },
            new User
            {
                Id = UserBId,
                Username = "mgr-leak-b",
                PasswordHash = "x",
                FullName = "Mgr B",
                Role = UserRole.Manager,
                StoreId = StoreBId,
                IsActive = true,
                CreatedAt = now
            });

        var plan = SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            true,
            now);
        ctx.SubscriptionPlans.Add(plan);

        foreach (var storeId in new[] { StoreAId, StoreBId })
        {
            var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
            ctx.StoreSubscriptions.Add(sub);
            ctx.StoreSubscriptionEvents.Add(StoreSubscriptionEvent.Create(
                storeId,
                sub.Id,
                fromStatus: null,
                toStatus: SubscriptionStatus.Trial,
                reason: StoreSubscriptionEvent.Reasons.TrialStarted,
                utcNow: now));
            ctx.SubscriptionCharges.Add(SubscriptionCharge.CreateSkeleton(
                storeId, sub.Id, SubscriptionPlan.SeedIds.B0, 0m, now));
            ctx.SubscriptionInvoiceHooks.Add(SubscriptionInvoiceHook.CreatePending(
                storeId, sub.Id, $"auth-{storeId:N}", 0m, now));

            ctx.CashShifts.Add(new CashShift
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                CashierId = storeId == StoreAId ? CashierAId : CashierBId,
                OpenedAt = now,
                OpeningBalance = 100m,
                ExpectedBalance = 100m,
                Status = CashShiftStatus.Open
            });

            ctx.StoreCustomers.Add(new StoreCustomer(
                Guid.NewGuid(),
                storeId,
                storeId == StoreAId ? "Customer A" : "Customer B",
                null,
                null,
                null,
                null,
                now));
        }

        var orderAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa11");
        var orderBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb11");
        var cartAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa22");
        var cartBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb22");
        var orderA = new EcommerceOrder(
            orderAId, StoreAId, cartAId, null, "Leak A Cust", "leak-a@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var orderB = new EcommerceOrder(
            orderBId, StoreBId, cartBId, null, "Leak B Cust", "leak-b@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        ctx.EcommerceOrders.AddRange(orderA, orderB);
        ctx.OrderAttentionHistory.Add(OrderAttentionHistory.Raised(
            orderA, OrderAttentionReason.InMediation, "leak-pay-a", now));
        ctx.OrderAttentionHistory.Add(OrderAttentionHistory.Raised(
            orderB, OrderAttentionReason.InMediation, "leak-pay-b", now));

        // MerchantAgreementDocuments survive ResetDatabaseAsync (migration seed).
        // Reuse the draft-744 Terms es-AR snapshot instead of inserting a duplicate.
        const string docVersion = "2026-10-28-draft-744";
        const string docSha = "4568fbe09bc31f906fbbdad6cf374acf9e4dc29a21895565051610d5ddfc943e";
        const string docLocale = "es-AR";

        ctx.MerchantAgreementAcceptances.Add(MerchantAgreementAcceptance.Create(
            StoreAId, UserAId, MerchantAgreementDocumentType.Terms, docVersion, docSha,
            docLocale, UserRole.Manager, "2026-10-29-checkbox", now));
        ctx.MerchantAgreementAcceptances.Add(MerchantAgreementAcceptance.Create(
            StoreBId, UserBId, MerchantAgreementDocumentType.Terms, docVersion, docSha,
            docLocale, UserRole.Manager, "2026-10-29-checkbox", now));

        await ctx.SaveChangesAsync();
    }
}
