using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing;

public sealed class SubscriptionBillingLedger : ISubscriptionBillingLedger
{
    private readonly PosDbContext _db;

    public SubscriptionBillingLedger(PosDbContext db) => _db = db;

    public Task<bool> ChargeExistsAsync(string providerPaymentId, CancellationToken cancellationToken = default) =>
        _db.SubscriptionCharges.AsNoTracking()
            .AnyAsync(c => c.ProviderPaymentId == providerPaymentId, cancellationToken);

    public async Task AddChargeAsync(SubscriptionCharge charge, CancellationToken cancellationToken = default) =>
        await _db.SubscriptionCharges.AddAsync(charge, cancellationToken);

    public async Task AddHookAsync(SubscriptionInvoiceHook hook, CancellationToken cancellationToken = default) =>
        await _db.SubscriptionInvoiceHooks.AddAsync(hook, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);
}
