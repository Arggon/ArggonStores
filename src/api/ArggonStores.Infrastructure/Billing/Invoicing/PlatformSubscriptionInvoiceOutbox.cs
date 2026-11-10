using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// PostgreSQL <see cref="IPlatformSubscriptionInvoiceOutbox"/> over <c>SubscriptionInvoiceHooks</c>.
/// <para>
/// Claim = short transaction with <c>SELECT … FOR UPDATE SKIP LOCKED</c> over Pending hooks that
/// have no live invoice row, followed by a lease write on <c>UpdatedAt</c> (see
/// <c>SubscriptionInvoiceHook</c> remarks). The row lock serializes concurrent claims; the
/// lease covers the window after the claim transaction commits and the worker is still issuing.
/// A crashed worker's hook becomes claimable again once the lease expires.
/// </para>
/// <para>
/// Claim runs under <c>RunAsPlatform</c> (cross-tenant sweep). Mark* runs under the caller's
/// <c>RunAs(storeId)</c> scope and is idempotent: a hook that is already Issued/Failed is not
/// rewritten.
/// </para>
/// </summary>
public sealed class PlatformSubscriptionInvoiceOutbox : IPlatformSubscriptionInvoiceOutbox
{
    private readonly PosDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly BillingOptions _options;
    private readonly ITenantContext? _tenant;

    public PlatformSubscriptionInvoiceOutbox(
        PosDbContext db,
        IOptions<BillingOptions> options,
        TimeProvider? timeProvider = null,
        ITenantContext? tenantContext = null)
    {
        _db = db;
        _options = options.Value;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tenant = tenantContext;
    }

    public async Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        if (maxCount <= 0)
            return Array.Empty<PlatformSubscriptionInvoiceHookClaim>();

        // The claim SQL is cross-tenant raw SQL (it bypasses EF HasQueryFilter on purpose), so it
        // must only run under an explicit platform scope (ADR-0008 / Security).
        if (_tenant is not null && !_tenant.IsPlatform)
            throw new InvalidOperationException(
                "PlatformSubscriptionInvoiceOutbox.ClaimPendingAsync requires RunAsPlatform (cross-tenant claim).");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var lease = TimeSpan.FromSeconds(Math.Clamp(
            _options.PlatformInvoicingLeaseSeconds <= 0 ? 300 : _options.PlatformInvoicingLeaseSeconds,
            1,
            3600));
        return await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            // Only Pending hooks without a live invoice row are claimable. An Authorized
            // invoice is still re-claimable exactly once so a crash between "authorized" and
            // "hook Issued" converges (IDEMPOTENCY: no second comprobante is ever requested).
            var ids = await _db.Database
                .SqlQuery<Guid>(
                    $"""
                    SELECT h."Id" AS "Value"
                    FROM "SubscriptionInvoiceHooks" h
                    WHERE h."Status" = {(int)SubscriptionInvoiceHookStatus.Pending}
                      AND h."UpdatedAt" <= {now}
                      AND NOT EXISTS (
                          SELECT 1
                          FROM "PlatformSubscriptionInvoices" i
                          WHERE i."SubscriptionInvoiceHookId" = h."Id"
                            AND i."Status" <> {(int)PlatformSubscriptionInvoiceStatus.Authorized})
                    ORDER BY h."CreatedAt"
                    LIMIT {maxCount}
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(cancellationToken);

            if (ids.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return [];
            }

            var hooks = await _db.SubscriptionInvoiceHooks
                .Where(h => ids.Contains(h.Id))
                .OrderBy(h => h.CreatedAt)
                .ToListAsync(cancellationToken);

            foreach (var hook in hooks)
                hook.MarkClaimed(now, lease);
            await _db.SaveChangesAsync(cancellationToken);

            var claims = hooks
                .Select(h => new PlatformSubscriptionInvoiceHookClaim(
                    h.Id,
                    h.StoreId,
                    h.StoreSubscriptionId,
                    h.AuthorizedPaymentId,
                    h.AmountArs,
                    h.CreatedAt))
                .ToList();

            await transaction.CommitAsync(cancellationToken);
            return claims;
        });
    }

    public async Task MarkIssuedAsync(
        Guid hookId,
        Guid fiscalDocumentId,
        CancellationToken cancellationToken = default)
    {
        var hook = await LoadHookAsync(hookId, cancellationToken);
        if (hook.Status != SubscriptionInvoiceHookStatus.Pending)
            return; // another worker already recorded the outcome; never double-issue.

        hook.MarkIssued(fiscalDocumentId, _timeProvider.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);

        var hook = await LoadHookAsync(hookId, cancellationToken);
        if (hook.Status != SubscriptionInvoiceHookStatus.Pending)
            return;

        hook.MarkFailed(errorCode, _timeProvider.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkNeedsReceptorAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);

        var hook = await LoadHookAsync(hookId, cancellationToken);
        if (hook.Status == SubscriptionInvoiceHookStatus.NeedsReceptor)
            return;
        if (hook.Status != SubscriptionInvoiceHookStatus.Pending)
            return;

        hook.MarkNeedsReceptor(errorCode, _timeProvider.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        CancellationToken cancellationToken = default)
    {
        if (sla <= TimeSpan.Zero)
            return [];

        if (_tenant is not null && !_tenant.IsPlatform)
            throw new InvalidOperationException(
                "PlatformSubscriptionInvoiceOutbox.ListPendingSlaBreachesAsync requires RunAsPlatform (cross-tenant sweep).");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var cutoff = now - sla;
        var rows = await _db.Database
            .SqlQuery<SlaBreachRow>(
                $"""
                SELECT h."Id" AS "HookId",
                       h."StoreId" AS "StoreId",
                       h."CreatedAt" AS "CreatedAtUtc"
                FROM "SubscriptionInvoiceHooks" h
                WHERE h."Status" = {(int)SubscriptionInvoiceHookStatus.Pending}
                  AND h."CreatedAt" < {cutoff}
                  AND (
                      h."UpdatedAt" > {now}
                      OR EXISTS (
                          SELECT 1
                          FROM "PlatformSubscriptionInvoices" i
                          WHERE i."SubscriptionInvoiceHookId" = h."Id"
                            AND i."Status" IN (
                                {(int)PlatformSubscriptionInvoiceStatus.Requesting},
                                {(int)PlatformSubscriptionInvoiceStatus.Unknown})
                      )
                  )
                ORDER BY h."CreatedAt"
                LIMIT 200
                """)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new PlatformSubscriptionInvoiceSlaBreach(r.HookId, r.StoreId, r.CreatedAtUtc))
            .ToList();
    }

    private async Task<Domain.Entities.SubscriptionInvoiceHook> LoadHookAsync(
        Guid hookId,
        CancellationToken cancellationToken)
    {
        return await _db.SubscriptionInvoiceHooks.SingleOrDefaultAsync(h => h.Id == hookId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"SubscriptionInvoiceHook {hookId} was not found in the current store scope.");
    }

    private sealed class SlaBreachRow
    {
        public Guid HookId { get; set; }
        public Guid StoreId { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
