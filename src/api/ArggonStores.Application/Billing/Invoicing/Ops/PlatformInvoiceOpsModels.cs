namespace ArggonStores.Application.Billing.Invoicing.Ops;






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


public sealed record ParkedInvoiceCodeCount(string? ErrorCode, int Count);


public sealed record ParkedInvoiceSummary(
    IReadOnlyList<ParkedInvoiceCodeCount> CountsByCode,
    int TotalParked,
    DateTime? OldestCreatedAtUtc);


public sealed record ParkedInvoiceHookState(
    Guid HookId,
    Guid StoreId,
    string? LastErrorCode,
    int Status,
    DateTime CreatedAtUtc,
    DateOnly? InvoiceDateOverride,
    bool HasInvoiceRow);


public sealed class RequeueParkedInvoiceHookRequest
{

    public DateOnly? InvoiceDate { get; init; }


    public string Reason { get; init; } = string.Empty;
}


public sealed class CloseParkedInvoiceHookRequest
{

    public string Reason { get; init; } = string.Empty;
}


public sealed record ParkedInvoiceHookResolutionDto(
    Guid HookId,
    Guid StoreId,
    string Status,
    DateOnly? InvoiceDateOverride,
    Guid AuditId);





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
