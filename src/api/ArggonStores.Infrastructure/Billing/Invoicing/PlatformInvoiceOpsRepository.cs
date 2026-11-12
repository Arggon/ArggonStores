using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// PostgreSQL <see cref="IPlatformInvoiceOpsRepository"/> for the #1266 parked-hook ops surface
/// (<c>task-1266-needsreceptor-out-of-window-ops</c>).
/// <para>
/// Reads are cross-tenant admin reads and fail closed unless the caller opened
/// <c>RunAsPlatform</c> (same rule as <see cref="PlatformSubscriptionInvoiceOutbox"/> claim/SLA
/// queries). Writes are single conditional UPDATEs on <c>SubscriptionInvoiceHooks</c> only: they
/// never touch <c>PlatformSubscriptionInvoices</c> or any fiscal snapshot column, and the
/// compare-and-swap includes the park code that was read so a concurrent re-park is not resolved
/// on stale data.
/// </para>
/// </summary>
public sealed class PlatformInvoiceOpsRepository : IPlatformInvoiceOpsRepository
{
    private readonly PosDbContext _db;
    private readonly ITenantContext? _tenant;

    public PlatformInvoiceOpsRepository(PosDbContext db, ITenantContext? tenantContext = null)
    {
        _db = db;
        _tenant = tenantContext;
    }

    public async Task<IReadOnlyList<ParkedInvoiceHookRow>> ListParkedNeedsReceptorAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        EnsurePlatformScope(nameof(ListParkedNeedsReceptorAsync));
        if (limit <= 0)
            return [];

        var rows = await _db.Database
            .SqlQuery<ParkedHookListRow>(
                $"""
                SELECT h."Id" AS "HookId",
                       h."StoreId" AS "StoreId",
                       h."StoreSubscriptionId" AS "StoreSubscriptionId",
                       h."AuthorizedPaymentId" AS "AuthorizedPaymentId",
                       h."AmountArs" AS "AmountArs",
                       h."LastErrorCode" AS "LastErrorCode",
                       h."CreatedAt" AS "CreatedAtUtc",
                       h."ReceptorRequeuedAt" AS "ReceptorRequeuedAtUtc",
                       h."InvoiceDateOverride" AS "InvoiceDateOverride",
                       EXISTS (
                           SELECT 1
                           FROM "PlatformSubscriptionInvoices" i
                           WHERE i."SubscriptionInvoiceHookId" = h."Id") AS "HasInvoiceRow"
                FROM "SubscriptionInvoiceHooks" h
                WHERE h."Status" = {(int)SubscriptionInvoiceHookStatus.NeedsReceptor}
                ORDER BY h."CreatedAt"
                LIMIT {limit}
                """)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new ParkedInvoiceHookRow(
                r.HookId,
                r.StoreId,
                r.StoreSubscriptionId,
                r.AuthorizedPaymentId,
                r.AmountArs,
                r.LastErrorCode,
                r.CreatedAtUtc,
                r.ReceptorRequeuedAtUtc,
                r.InvoiceDateOverride,
                r.HasInvoiceRow))
            .ToList();
    }

    public async Task<ParkedInvoiceSummary> GetParkedSummaryAsync(CancellationToken cancellationToken = default)
    {
        EnsurePlatformScope(nameof(GetParkedSummaryAsync));

        var rows = await _db.Database
            .SqlQuery<ParkedHookSummaryRow>(
                $"""
                SELECT h."LastErrorCode" AS "ErrorCode",
                       COUNT(*)::int AS "Count",
                       MIN(h."CreatedAt") AS "OldestCreatedAtUtc"
                FROM "SubscriptionInvoiceHooks" h
                WHERE h."Status" = {(int)SubscriptionInvoiceHookStatus.NeedsReceptor}
                GROUP BY h."LastErrorCode"
                ORDER BY h."LastErrorCode"
                """)
            .ToListAsync(cancellationToken);

        var counts = rows
            .Select(r => new ParkedInvoiceCodeCount(r.ErrorCode, r.Count))
            .ToList();
        var total = counts.Sum(c => c.Count);
        DateTime? oldest = rows.Count == 0 ? null : rows.Min(r => r.OldestCreatedAtUtc);
        return new ParkedInvoiceSummary(counts, total, oldest);
    }

    public async Task<ParkedInvoiceHookState?> FindHookStateAsync(
        Guid hookId,
        CancellationToken cancellationToken = default)
    {
        EnsurePlatformScope(nameof(FindHookStateAsync));

        var rows = await _db.Database
            .SqlQuery<ParkedHookStateRow>(
                $"""
                SELECT h."Id" AS "HookId",
                       h."StoreId" AS "StoreId",
                       h."LastErrorCode" AS "LastErrorCode",
                       h."Status" AS "Status",
                       h."CreatedAt" AS "CreatedAtUtc",
                       h."InvoiceDateOverride" AS "InvoiceDateOverride",
                       EXISTS (
                           SELECT 1
                           FROM "PlatformSubscriptionInvoices" i
                           WHERE i."SubscriptionInvoiceHookId" = h."Id") AS "HasInvoiceRow"
                FROM "SubscriptionInvoiceHooks" h
                WHERE h."Id" = {hookId}
                """)
            .ToListAsync(cancellationToken);

        return rows.Count == 0
            ? null
            : new ParkedInvoiceHookState(
                rows[0].HookId,
                rows[0].StoreId,
                rows[0].LastErrorCode,
                rows[0].Status,
                rows[0].CreatedAtUtc,
                rows[0].InvoiceDateOverride,
                rows[0].HasInvoiceRow);
    }

    public async Task<bool> TryRequeueWithInvoiceDateAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateOnly invoiceDate,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedErrorCode);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

        // CAS: Id + StoreId + Status=NeedsReceptor + the park code read before the transaction.
        // 0 rows leaves the row untouched (concurrent receptor promotion/re-park/lost race).
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "SubscriptionInvoiceHooks"
            SET "Status" = {(int)SubscriptionInvoiceHookStatus.Pending},
                "LastErrorCode" = NULL,
                "InvoiceDateOverride" = {invoiceDate},
                "ReceptorRequeuedAt" = {now},
                "UpdatedAt" = {now}
            WHERE "Id" = {hookId}
              AND "StoreId" = {storeId}
              AND "Status" = {(int)SubscriptionInvoiceHookStatus.NeedsReceptor}
              AND "LastErrorCode" = {expectedErrorCode}
            """,
            cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TryCloseAsNotInvoiceableAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedErrorCode);
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

        // LastErrorCode keeps the original park code for traceability; the human reason lives in
        // the insert-only PlatformAudits row (same transaction) and no fiscal column is written.
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "SubscriptionInvoiceHooks"
            SET "Status" = {(int)SubscriptionInvoiceHookStatus.NotInvoiceable},
                "UpdatedAt" = {now}
            WHERE "Id" = {hookId}
              AND "StoreId" = {storeId}
              AND "Status" = {(int)SubscriptionInvoiceHookStatus.NeedsReceptor}
              AND "LastErrorCode" = {expectedErrorCode}
            """,
            cancellationToken);
        return rows == 1;
    }

    private void EnsurePlatformScope(string operation)
    {
        if (_tenant is null || !_tenant.IsPlatform)
        {
            throw new InvalidOperationException(
                $"PlatformInvoiceOpsRepository.{operation} requires RunAsPlatform (cross-tenant admin read).");
        }
    }

    private sealed class ParkedHookListRow
    {
        public Guid HookId { get; set; }
        public Guid StoreId { get; set; }
        public Guid StoreSubscriptionId { get; set; }
        public string AuthorizedPaymentId { get; set; } = string.Empty;
        public decimal AmountArs { get; set; }
        public string? LastErrorCode { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? ReceptorRequeuedAtUtc { get; set; }
        public DateOnly? InvoiceDateOverride { get; set; }
        public bool HasInvoiceRow { get; set; }
    }

    private sealed class ParkedHookSummaryRow
    {
        public string? ErrorCode { get; set; }
        public int Count { get; set; }
        public DateTime OldestCreatedAtUtc { get; set; }
    }

    private sealed class ParkedHookStateRow
    {
        public Guid HookId { get; set; }
        public Guid StoreId { get; set; }
        public string? LastErrorCode { get; set; }
        public int Status { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateOnly? InvoiceDateOverride { get; set; }
        public bool HasInvoiceRow { get; set; }
    }
}
