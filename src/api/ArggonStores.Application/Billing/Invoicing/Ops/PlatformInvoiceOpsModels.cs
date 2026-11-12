namespace ArggonStores.Application.Billing.Invoicing.Ops;

/// <summary>
/// Bounded cross-tenant projection of one parked <c>NeedsReceptor</c> hook for the PlatformAdmin
/// ops list. Deliberately excludes receptor CUIT/DocNro/name (PII) and every fiscal snapshot;
/// the MP payment reference is kept so an owed invoice stays traceable to its charge.
/// </summary>
public sealed record ParkedInvoiceHookRow(
    Guid HookId,
    Guid StoreId,
    Guid StoreSubscriptionId,
    string AuthorizedPaymentId,
    decimal AmountArs,
    string? LastErrorCode,
    DateTime CreatedAtUtc,
    DateTime? ReceptorRequeuedAtUtc,
    DateOnly? InvoiceDateOverride,
    bool HasInvoiceRow);

/// <summary>Parked count for one <c>LastErrorCode</c> (bounded: one row per distinct code).</summary>
public sealed record ParkedInvoiceCodeCount(string? ErrorCode, int Count);

/// <summary>Bounded aggregate over every parked hook, used by the ops list and the worker metric.</summary>
public sealed record ParkedInvoiceSummary(
    IReadOnlyList<ParkedInvoiceCodeCount> CountsByCode,
    int TotalParked,
    DateTime? OldestCreatedAtUtc);

/// <summary>Internal-only: full hook state read under the platform scope before a resolution CAS.</summary>
public sealed record ParkedInvoiceHookState(
    Guid HookId,
    Guid StoreId,
    string? LastErrorCode,
    int Status,
    DateTime CreatedAtUtc,
    DateOnly? InvoiceDateOverride,
    bool HasInvoiceRow);

/// <summary>Request: audited re-date of an out-of-window parked hook (ops resolution).</summary>
public sealed class RequeueParkedInvoiceHookRequest
{
    /// <summary>ART business date to use as the <c>CbteFch</c> basis (inside the official window, never before the hook date).</summary>
    public DateOnly? InvoiceDate { get; init; }

    /// <summary>Why ops re-dates this hook. Stored in the insert-only <c>PlatformAudits</c> row.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>Request: audited close of a parked hook as not invoiceable (terminal write-off).</summary>
public sealed class CloseParkedInvoiceHookRequest
{
    /// <summary>Why ops closes this hook as not invoiceable. Stored in the insert-only <c>PlatformAudits</c> row.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>Response after an audited resolution applied.</summary>
public sealed record ParkedInvoiceHookResolutionDto(
    Guid HookId,
    Guid StoreId,
    string Status,
    DateOnly? InvoiceDateOverride,
    Guid AuditId);

/// <summary>
/// Ops conflict (mapped to HTTP 409). <see cref="Code"/> is a controlled, non-PII reason the
/// PlatformAdmin surface can show; never a database message.
/// </summary>
public sealed class PlatformInvoiceHookConflictException : Exception
{
    public const string HookNotParked = "HOOK_NOT_PARKED";
    public const string DataParkStoreOwned = "DATA_PARK_STORE_OWNED";
    public const string WrongParkCode = "WRONG_PARK_CODE";
    public const string InvoiceEvidencePresent = "INVOICE_EVIDENCE_PRESENT";
    public const string LostCompareAndSwap = "LOST_COMPARE_AND_SWAP";

    public PlatformInvoiceHookConflictException(string code)
        : base(code) => Code = code;

    public string Code { get; }
}
