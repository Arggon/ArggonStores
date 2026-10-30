using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Restricted fiscal archive copy of a <see cref="StoreSubscriptionEvent"/>
/// needed for the billing audit trail (#1003a). Append-only source stays soft-closed
/// in OLTP (never hard-DELETE). Not <c>ITenantScoped</c>.
/// </summary>
public sealed class FiscalArchiveBillingEvent
{
    private FiscalArchiveBillingEvent()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid SourceEventId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public SubscriptionStatus? FromStatus { get; private set; }
    public SubscriptionStatus ToStatus { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string? ProviderReference { get; private set; }
    public string? PayloadDigest { get; private set; }
    public DateTime SourceCreatedAt { get; private set; }
    public string? StoreCuit { get; private set; }
    public string? StoreLegalName { get; private set; }
    public string? StoreBillingAddress { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }
    public DateTime ArchivedAt { get; private set; }

    public static FiscalArchiveBillingEvent FromEvent(
        StoreSubscriptionEvent evt,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc)
    {
        FiscalArchiveGuards.ValidateTiming(fiscalYearEnd, retainUntil, evt.CreatedAt, archivedAtUtc);
        return new FiscalArchiveBillingEvent
        {
            Id = Guid.NewGuid(),
            StoreId = evt.StoreId,
            SourceEventId = evt.Id,
            StoreSubscriptionId = evt.StoreSubscriptionId,
            FromStatus = evt.FromStatus,
            ToStatus = evt.ToStatus,
            Reason = evt.Reason,
            ProviderReference = evt.ProviderReference,
            PayloadDigest = evt.PayloadDigest,
            SourceCreatedAt = evt.CreatedAt,
            StoreCuit = storeCuit,
            StoreLegalName = storeLegalName,
            StoreBillingAddress = storeBillingAddress,
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
            ArchivedAt = DateTime.SpecifyKind(archivedAtUtc, DateTimeKind.Utc),
        };
    }
}
