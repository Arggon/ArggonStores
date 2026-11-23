namespace ArggonStores.Application.Billing.Invoicing;





public interface IPlatformSubscriptionInvoiceOutbox
{





    Task<IReadOnlyList<PlatformSubscriptionInvoiceHookClaim>> ClaimPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default);









    Task<DateTime?> RenewLeaseAsync(
        Guid hookId,
        DateTime heldLeaseUntilUtc,
        CancellationToken cancellationToken = default);

    Task MarkIssuedAsync(
        Guid hookId,
        Guid fiscalDocumentId,
        CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid hookId,
        string errorCode,
        CancellationToken cancellationToken = default);








    Task<bool> MarkNeedsReceptorAsync(
        Guid hookId,
        Guid storeId,
        string errorCode,
        DateTime renewedLeaseUntilUtc,
        CancellationToken cancellationToken = default);








    Task<IReadOnlyList<PlatformSubscriptionInvoiceSlaBreach>> ListPendingSlaBreachesAsync(
        TimeSpan sla,
        DateTime utcNow,
        CancellationToken cancellationToken = default);


    public const int SlaBreachLimit = 200;
}
