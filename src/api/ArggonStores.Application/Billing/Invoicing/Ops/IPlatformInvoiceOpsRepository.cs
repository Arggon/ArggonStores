namespace ArggonStores.Application.Billing.Invoicing.Ops;












public interface IPlatformInvoiceOpsRepository
{

    Task<IReadOnlyList<ParkedInvoiceHookRow>> ListParkedNeedsReceptorAsync(
        int limit,
        CancellationToken cancellationToken = default);


    Task<ParkedInvoiceSummary> GetParkedSummaryAsync(CancellationToken cancellationToken = default);


    Task<ParkedInvoiceHookState?> FindHookStateAsync(
        Guid hookId,
        CancellationToken cancellationToken = default);





    Task<bool> TryRequeueWithInvoiceDateAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateOnly invoiceDate,
        DateTime utcNow,
        CancellationToken cancellationToken = default);





    Task<bool> TryCloseAsNotInvoiceableAsync(
        Guid hookId,
        Guid storeId,
        string expectedErrorCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
