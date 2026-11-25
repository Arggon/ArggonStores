using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Billing.Invoicing;

public interface IPlatformSubscriptionInvoiceStore
{
    Task<PlatformSubscriptionInvoice?> FindByHookIdAsync(
        Guid hookId,
        CancellationToken cancellationToken = default);

    Task<PlatformSubscriptionInvoiceContext> LoadContextAsync(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        CancellationToken cancellationToken = default);

    Task<bool> TryAddAsync(
        PlatformSubscriptionInvoice invoice,
        CancellationToken cancellationToken = default);

    Task MarkAuthorizedAsync(
        Guid invoiceId,
        PlatformInvoiceAuthorization authorization,
        CancellationToken cancellationToken = default);

    Task MarkRejectedAsync(
        Guid invoiceId,
        PlatformSubscriptionInvoiceAttempt attempt,
        string? arcaResultCode,
        string? observations,
        CancellationToken cancellationToken = default);

    Task MarkUnknownAsync(
        Guid invoiceId,
        string? observations,
        CancellationToken cancellationToken = default);

    Task AddAttemptAsync(
        PlatformSubscriptionInvoiceAttempt attempt,
        CancellationToken cancellationToken = default);

    Task<DateOnly?> GetLastAuthorizedCbteFchAsync(
        Guid issuerId,
        string environment,
        int ptoVta,
        int cbteTipo,
        CancellationToken cancellationToken = default);
}

public sealed record PlatformSubscriptionInvoiceContext(
    Guid? SubscriptionChargeId,
    PlatformInvoiceReceiver? Receiver,
    DateOnly? ServicePeriodStart,
    DateOnly? ServicePeriodEnd);

public sealed record PlatformInvoiceReceiver(
    string DocTipo,
    string DocNro,
    string Name,
    string IvaCondition,
    int CondicionIvaReceptorId);

public sealed record PlatformInvoiceAuthorization(
    string Cae,
    DateOnly CaeFchVto,
    DateOnly CbteFch,
    string? QrJson,
    string? QrUrl,
    string? ArcaResultCode,
    string? Observations,

    string? PdfBlobUri = null,

    string? ArcaRequestXml = null,

    string? ArcaResponseXml = null);
