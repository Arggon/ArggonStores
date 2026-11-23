using ArggonStores.Application.PlatformAdmin;

namespace ArggonStores.Application.Billing.Invoicing.Ops;











public interface IPlatformInvoiceOpsService
{

    Task<PlatformInvoiceParkedHooksResponse> GetParkedHooksAsync(
        int take,
        CancellationToken cancellationToken = default);






    Task<ParkedInvoiceHookResolutionDto?> RequeueWithInvoiceDateAsync(
        Guid hookId,
        RequeueParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);





    Task<ParkedInvoiceHookResolutionDto?> CloseAsNotInvoiceableAsync(
        Guid hookId,
        CloseParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}


public sealed record PlatformInvoiceParkedHooksResponse(
    int TotalParked,
    int DataParkCount,
    int NonDataParkCount,
    int Limit,
    bool Truncated,
    DateTime? OldestCreatedAtUtc,
    IReadOnlyList<PlatformInvoiceParkedHookDto> Hooks);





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
