namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>What the #974 worker did with one claimed hook (also the sweep metrics unit).</summary>
public enum PlatformInvoicingProcessOutcome
{
    /// <summary>Nothing to do: an invoice row already exists, or a concurrent worker won the claim.</summary>
    Ignored = 0,

    /// <summary>Manual issuing mode: invoice parked <c>PendingManual</c>; ops records the CAE later.</summary>
    PendingManual = 1,

    /// <summary>ARCA authorized the Factura C; hook marked <c>Issued</c>.</summary>
    Issued = 2,

    /// <summary>Terminal failure for this hook (rejected / receiver missing / issuer missing).</summary>
    Failed = 3,

    /// <summary>Ambiguous ARCA result: invoice <c>Unknown</c> holds the number; reconcile owns it.</summary>
    Unknown = 4,

    /// <summary>Transient pre-number failure (issuer/gateway timeout): hook stays Pending for retry.</summary>
    RetryLater = 5,

    /// <summary>
    /// Hook parked <c>NeedsReceptor</c> (not claimable): incomplete receptor, or CbteFch outside
    /// the official window / AFIP error 10016. No invoice row and no ARCA call.
    /// </summary>
    ParkedForReview = 6,
}

/// <summary>
/// #974 invoice-outbox handler: one claimed <see cref="PlatformSubscriptionInvoiceHookClaim"/>
/// in, one issuance attempt out. Manual mode parks the invoice; automated mode drives the
/// platform invoicing gateway. Independent of the charge/access path by construction.
/// </summary>
public interface IPlatformSubscriptionInvoiceProcessor
{
    /// <summary>
    /// Processes a hook claim. Never throws for an ARCA/business outcome — it marks the hook
    /// <c>Issued</c>/<c>Failed</c> (or leaves it Pending for retry) and reports the outcome.
    /// </summary>
    Task<PlatformInvoicingProcessOutcome> ProcessAsync(
        PlatformSubscriptionInvoiceHookClaim claim,
        CancellationToken cancellationToken = default);
}
