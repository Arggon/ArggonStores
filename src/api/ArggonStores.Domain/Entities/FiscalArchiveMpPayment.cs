using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Restricted fiscal archive copy of a storefront <see cref="PaymentTransaction"/>
/// (archived through its parent <see cref="EcommerceOrder"/> — no StoreId on the
/// source row until ADR-0008 S4). Also usable for subscription MP payment ids
/// kept with billing charges. Not <c>ITenantScoped</c> (platform retention).
/// </summary>
public sealed class FiscalArchiveMpPayment
{
    private FiscalArchiveMpPayment()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid? SourcePaymentTransactionId { get; private set; }
    public Guid? EcommerceOrderId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string? ProviderPaymentId { get; private set; }
    public string? ProviderReference { get; private set; }
    public decimal Amount { get; private set; }
    public decimal? RefundedAmount { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTime SourceCreatedAt { get; private set; }
    public string? StoreCuit { get; private set; }
    public string? StoreLegalName { get; private set; }
    public string? StoreBillingAddress { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }
    public DateTime ArchivedAt { get; private set; }

    public static FiscalArchiveMpPayment FromStorefrontPayment(
        Guid storeId,
        PaymentTransaction payment,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc)
    {
        FiscalArchiveGuards.ValidateTiming(fiscalYearEnd, retainUntil, payment.CreatedAt, archivedAtUtc);
        return new FiscalArchiveMpPayment
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            SourcePaymentTransactionId = payment.Id,
            EcommerceOrderId = payment.EcommerceOrderId,
            Provider = payment.Provider,
            ProviderPaymentId = payment.ProviderPaymentId,
            ProviderReference = payment.ProviderReference,
            Amount = payment.Amount,
            RefundedAmount = payment.RefundedAmount,
            Status = payment.Status,
            SourceCreatedAt = payment.CreatedAt,
            StoreCuit = storeCuit,
            StoreLegalName = storeLegalName,
            StoreBillingAddress = storeBillingAddress,
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
            ArchivedAt = DateTime.SpecifyKind(archivedAtUtc, DateTimeKind.Utc),
        };
    }
}
