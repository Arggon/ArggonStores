using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Common;

public static class SubscriptionInvoiceHookSeeder
{
    public static async Task ParkNeedsReceptorAsync(
        string connectionString,
        Guid storeId,
        Guid hookId,
        string errorCode,
        DateTime parkedAtUtc)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        var options = new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new PosDbContext(options, tenant);
        var outbox = new PlatformSubscriptionInvoiceOutbox(
            db,
            Options.Create(new BillingOptions()),
            new FakeTimeProvider(DateTime.SpecifyKind(parkedAtUtc, DateTimeKind.Utc)),
            tenant);

        PlatformSubscriptionInvoiceHookClaim claim;
        using (tenant.RunAsPlatform("test-park-invoice-hook-claim"))
            claim = Assert.Single(await outbox.ClaimPendingAsync(1));
        Assert.Equal(hookId, claim.HookId);

        using (tenant.RunAs(storeId, "test-park-invoice-hook"))
            Assert.True(await outbox.MarkNeedsReceptorAsync(hookId, storeId, errorCode, claim.LeaseUntilUtc));
    }
}
