using ArggonStores.Application.PlatformAdmin;

namespace ArggonStores.Application.Billing.Invoicing.Ops;

/// <summary>
/// #1266 ops visibility + audited resolution for parked <c>NeedsReceptor</c> hooks
/// (<c>task-1266-needsreceptor-out-of-window-ops</c>), surfaced through PlatformAdmin.
/// <para>
/// Visibility is a bounded cross-tenant list/aggregate (not log-only). Resolution has exactly two
/// audited transitions: re-date an <c>OUTSIDE_CBTEFCH_WINDOW</c> park to a date inside the official
/// window (it re-enters the normal flag-gated worker; nothing is issued here), or close it as
/// not invoiceable with a reason. There is no hand-typed CAE path and no fiscal-snapshot write.
/// </para>
/// </summary>
public interface IPlatformInvoiceOpsService
{
    /// <summary>Bounded parked-hook list + aggregates for the ops surface.</summary>
    Task<PlatformInvoiceParkedHooksResponse> GetParkedHooksAsync(
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Audited re-date resolution. Returns <see langword="null"/> when the hook does not exist;
    /// throws <see cref="PlatformInvoiceHookConflictException"/> for non-resolvable states and
    /// <c>DomainValidationException</c> for invalid input.
    /// </summary>
    Task<ParkedInvoiceHookResolutionDto?> RequeueWithInvoiceDateAsync(
        Guid hookId,
        RequeueParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Audited close-as-not-invoiceable resolution. Returns <see langword="null"/> when the hook does
    /// not exist; throws <see cref="PlatformInvoiceHookConflictException"/> for non-resolvable states.
    /// </summary>
    Task<ParkedInvoiceHookResolutionDto?> CloseAsNotInvoiceableAsync(
        Guid hookId,
        CloseParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}

/// <summary>Bounded ops list response: aggregates + at most <see cref="Limit"/> hook rows.</summary>
public sealed record PlatformInvoiceParkedHooksResponse(
    int TotalParked,
    int DataParkCount,
    int NonDataParkCount,
    int Limit,
    bool Truncated,
    DateTime? OldestCreatedAtUtc,
    IReadOnlyList<PlatformInvoiceParkedHookDto> Hooks);

/// <summary>
/// One parked hook in the ops list. No receptor PII and no fiscal snapshot fields; the flags tell
/// the operator which audited action is applicable right now.
/// </summary>
public sealed record PlatformInvoiceParkedHookDto(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    string? ErrorCode,
    string Kind,
    DateTime CreatedAtUtc,
    int AgeHours,
    DateTime? ReceptorRequeuedAtUtc,
    DateOnly? InvoiceDateOverride,
    bool HasInvoiceRow,
    bool OutsideWindowNow,
    bool CanRequeueWithDate,
    bool CanClose);
