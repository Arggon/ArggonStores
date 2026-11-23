namespace ArggonStores.Application.Billing.Invoicing;


public enum PlatformInvoicingProcessOutcome
{

    Ignored = 0,


    PendingManual = 1,


    Issued = 2,


    Failed = 3,


    Unknown = 4,


    RetryLater = 5,





    ParkedForReview = 6,
}






public interface IPlatformSubscriptionInvoiceProcessor
{




    Task<PlatformInvoicingProcessOutcome> ProcessAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        CancellationToken cancellationToken = default);
}
