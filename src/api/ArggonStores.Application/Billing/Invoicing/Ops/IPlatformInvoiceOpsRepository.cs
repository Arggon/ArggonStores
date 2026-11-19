namespace ArggonStores.Application.Billing.Invoicing.Ops;

/// <summary>
/// Persistence port for the #1266 parked-hook ops surface
/// (<c>task-1266-needsreceptor-out-of-window-ops</c>).
/// <para>
/// Every read requires the caller's explicit <c>RunAsPlatform</c> scope: the queries are
/// cross-tenant admin reads and must never run under a store scope. Both resolution writes are a
/// single compare-and-swap (Id + StoreId + Status=NeedsReceptor + the park code that was read),
/// executed under <c>RunAs(storeId)</c>, and never touch <c>PlatformSubscriptionInvoices</c> or any
/// fiscal snapshot column.
/// </para>
/// </summary>
public interface IPlatformInvoiceOpsRepository
{
    /// <summary>Bounded list of parked hooks, oldest <c>CreatedAt</c> first. Requires platform scope.</summary>
    Task<IReadOnlyList<ParkedInvoiceHookRow>> ListParkedNeedsReceptorAsync(
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Counts per park code + oldest parked <c>CreatedAt</c>. Requires platform scope.</summary>
    Task<ParkedInvoiceSummary> GetParkedSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Single parked-hook state read (any status) by id. Requires platform scope.</summary>
    Task<ParkedInvoiceHookState?> FindHookStateAsync(
        Guid hookId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// NeedsReceptor → Pending with an invoice-date override, only when the row is still
    /// NeedsReceptor with the same park code. Returns false on a lost CAS (0 rows).
    /// </summary>
    Task<bool> TryRequeueWithInvoiceDateAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateOnly invoiceDate,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// NeedsReceptor → NotInvoiceable, only when the row is still NeedsReceptor with the same
    /// park code. Returns false on a lost CAS (0 rows).
    /// </summary>
    Task<bool> TryCloseAsNotInvoiceableAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
