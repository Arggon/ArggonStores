using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Persists the #974 platform invoice row for a claimed hook. Implemented in Infrastructure;
/// the Application worker never touches EF or raw SQL (clean-architecture boundary).
/// Every method runs under the caller's <c>RunAs(storeId)</c> scope.
/// </summary>
public interface IPlatformSubscriptionInvoiceStore
{
    /// <summary>Existing invoice for the hook, if any — the DB row is the no-double-issue gate.</summary>
    Task<PlatformSubscriptionInvoice?> FindByHookIdAsync(
        Guid hookId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the receiver snapshot / service period for the claimed hook. The charge is
    /// looked up by its server-side <c>ProviderPaymentId</c> (= hook <c>AuthorizedPaymentId</c>).
    /// </summary>
    Task<PlatformSubscriptionInvoiceContext> LoadContextAsync(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts the invoice row. Returns false when a unique constraint already holds the row
    /// (concurrent worker / duplicate charge / reused ARCA number) — the caller must not issue.
    /// </summary>
    Task<bool> TryAddAsync(
        PlatformSubscriptionInvoice invoice,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists the Authorized transition through the DB DEFINER helper
    /// (<c>platform_subscription_invoice_mark_authorized</c>): CAE/QR columns are not
    /// directly writable by the app role (design-974 §9.6 / #1162 review).
    /// </summary>
    Task MarkAuthorizedAsync(
        Guid invoiceId,
        PlatformInvoiceAuthorization authorization,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Clear ARCA result R: Rejected and release <c>CbteNro</c> (gap-free numbering). The
    /// release trigger requires the matching audit attempt row in the SAME transaction, so the
    /// implementation persists <paramref name="attempt"/> and the transition atomically.
    /// </summary>
    Task MarkRejectedAsync(
        Guid invoiceId,
        PlatformSubscriptionInvoiceAttempt attempt,
        string? arcaResultCode,
        string? observations,
        CancellationToken cancellationToken = default);

    /// <summary>Ambiguous/timed-out ARCA result: keep the reserved <c>CbteNro</c>; reconcile owns it.</summary>
    Task MarkUnknownAsync(
        Guid invoiceId,
        string? observations,
        CancellationToken cancellationToken = default);

    /// <summary>Appends an audit attempt row; concurrent duplicates are ignored (ON CONFLICT DO NOTHING).</summary>
    Task AddAttemptAsync(
        PlatformSubscriptionInvoiceAttempt attempt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Latest Authorized <c>CbteFch</c> for the same issuer, environment, PtoVta and CbteTipo from
    /// our stored platform invoices (AFIP error 10016 ordering is per issuer CUIT + environment).
    /// Cross-tenant: the platform issuer's numbering is shared across stores.
    /// </summary>
    Task<DateOnly?> GetLastAuthorizedCbteFchAsync(
        Guid issuerId,
        string environment,
        int ptoVta,
        int cbteTipo,
        CancellationToken cancellationToken = default);
}

/// <summary>Receiver snapshot + billing-cycle dates needed to build the Factura C.</summary>
public sealed record PlatformSubscriptionInvoiceContext(
    Guid? SubscriptionChargeId,
    PlatformInvoiceReceiver? Receiver,
    DateOnly? ServicePeriodStart,
    DateOnly? ServicePeriodEnd);

/// <summary>
/// Receiver fiscal identity from the store receptor billing profile (design-974 §5.1 fail-closed;
/// task-974-receptor-doc-required). <see cref="IvaCondition"/> is the receptor condition key and
/// <see cref="CondicionIvaReceptorId"/> the ARCA ID re-resolved at issue time (mandatory in every
/// CAE request from 01/12/2026, ARCA manual v4.8 error 10246).
/// </summary>
public sealed record PlatformInvoiceReceiver(
    string DocTipo,
    string DocNro,
    string Name,
    string IvaCondition,
    int CondicionIvaReceptorId);

/// <summary>Authorized fields persisted through the DEFINER helper (no secrets in logs).</summary>
public sealed record PlatformInvoiceAuthorization(
    string Cae,
    DateOnly CaeFchVto,
    DateOnly CbteFch,
    string? QrJson,
    string? QrUrl,
    string? ArcaResultCode,
    string? Observations,
    /// <summary>Storage key / URI for the PDF built from authorized fields (fake store OK).</summary>
    string? PdfBlobUri = null,
    /// <summary>Sanitized ARCA request XML archive (Legal MUST).</summary>
    string? ArcaRequestXml = null,
    /// <summary>Sanitized ARCA response XML archive (Legal MUST).</summary>
    string? ArcaResponseXml = null);
