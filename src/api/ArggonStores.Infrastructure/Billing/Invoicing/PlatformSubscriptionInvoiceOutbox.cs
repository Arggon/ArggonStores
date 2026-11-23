using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Invoicing;





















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





    public static int ComputeLeaseSeconds(BillingOptions options, int batchSize)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configured = options.PlatformInvoicingLeaseSeconds <= 0
            ? 300
            : options.PlatformInvoicingLeaseSeconds;
        var gateway = options.PlatformInvoicingGatewayTimeoutSeconds <= 0
            ? 30
            : options.PlatformInvoicingGatewayTimeoutSeconds;
        var sizedBatch = Math.Max(1, batchSize);
        var sized = sizedBatch * (2 * gateway + 30) + 60;
        return Math.Clamp(Math.Max(configured, sized), 1, 3600);
    }

    public async Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        if (maxCount <= 0)
            return Array.Empty<PlatformSubscriptionInvoiceHookClaim>();



        if (_tenant is null || !_tenant.IsPlatform)
            throw new InvalidOperationException(
                "PlatformSubscriptionInvoiceOutbox.ClaimPendingAsync requires RunAsPlatform (cross-tenant claim).");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var lease = TimeSpan.FromSeconds(ComputeLeaseSeconds(_options, maxCount));
        return await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);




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
                    h.CreatedAt,
                    h.UpdatedAt,

                    h.InvoiceDateOverride))
                .ToList();

            await transaction.CommitAsync(cancellationToken);
            return claims;
        });
    }

    public async Task<DateTime?> RenewLeaseAsync(
        Guid hookId,
        DateTime heldLeaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var held = SubscriptionInvoiceHook.TruncateToMicroseconds(heldLeaseUntilUtc);



        var configured = _options.PlatformInvoicingLeaseSeconds <= 0
            ? 300
            : _options.PlatformInvoicingLeaseSeconds;
        var lease = TimeSpan.FromSeconds(Math.Clamp(configured, 1, 3600));
        var candidate = SubscriptionInvoiceHook.TruncateToMicroseconds(now + lease);
        var leaseUntil = candidate > held ? candidate : held;




        var affected = await _db.SubscriptionInvoiceHooks
            .Where(h => h.Id == hookId
                && h.Status == SubscriptionInvoiceHookStatus.Pending
                && h.UpdatedAt > now
                && h.UpdatedAt == held)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(h => h.UpdatedAt, leaseUntil),
                cancellationToken);

        return affected == 1 ? leaseUntil : null;
    }

    public async Task MarkIssuedAsync(
        Guid hookId,
        Guid fiscalDocumentId,
        CancellationToken cancellationToken = default)
    {
        var hook = await LoadHookAsync(hookId, cancellationToken);

        if (hook.Status == SubscriptionInvoiceHookStatus.Issued)
            return;
        if (hook.Status is not (SubscriptionInvoiceHookStatus.Pending or SubscriptionInvoiceHookStatus.Failed))
            return;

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

    public async Task<bool> MarkNeedsReceptorAsync(
        Guid hookId,
        Guid storeId,
        string errorCode,
        DateTime renewedLeaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        var code = errorCode.Trim();
        if (code.Length > SubscriptionInvoiceHook.LastErrorCodeMaxLength)
            throw new ArgumentOutOfRangeException(
                nameof(errorCode),
                $"LastErrorCode must be at most {SubscriptionInvoiceHook.LastErrorCodeMaxLength} characters.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var held = SubscriptionInvoiceHook.TruncateToMicroseconds(renewedLeaseUntilUtc);



        var affected = await _db.SubscriptionInvoiceHooks
            .Where(h => h.Id == hookId
                && h.StoreId == storeId
                && h.Status == SubscriptionInvoiceHookStatus.Pending
                && h.UpdatedAt == held)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(h => h.Status, SubscriptionInvoiceHookStatus.NeedsReceptor)
                    .SetProperty(h => h.LastErrorCode, code)
                    .SetProperty(h => h.UpdatedAt, now),
                cancellationToken);

        return affected == 1;
    }

    public async Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        if (sla <= TimeSpan.Zero)
            return [];


        if (_tenant is null || !_tenant.IsPlatform)
            throw new InvalidOperationException(
                "PlatformSubscriptionInvoiceOutbox.ListPendingSlaBreachesAsync requires RunAsPlatform (cross-tenant sweep).");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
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
                LIMIT {IPlatformSubscriptionInvoiceOutbox.SlaBreachLimit}
                """)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new PlatformSubscriptionInvoiceSlaBreach(r.HookId, r.StoreId, r.CreatedAtUtc))
            .ToList();
    }

    private async Task<SubscriptionInvoiceHook> LoadHookAsync(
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
