namespace ArggonStores.Domain.Entities;

/// <summary>
/// Restricted fiscal archive copy of a <see cref="SubscriptionCharge"/> (#1003a).
/// Not <c>ITenantScoped</c>: platform retention store; access only via dedicated
/// archive repository with explicit StoreId predicates + restricted DB grants.
/// Operational Factura C / NC tables land in #974 schema; separate fiscal-archive copies of those remain deferred.
/// </summary>
public sealed class FiscalArchiveBillingCharge
{
    private FiscalArchiveBillingCharge()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid SourceChargeId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public Guid PlanId { get; private set; }
    public decimal AmountArs { get; private set; }
    public string Currency { get; private set; } = "ARS";
    public string? ProviderPaymentId { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public DateTime SourceCreatedAt { get; private set; }
    /// <summary>Store snapshot at archive time (CUIT / legal name / billing address only).</summary>
    public string? StoreCuit { get; private set; }
    public string? StoreLegalName { get; private set; }
    public string? StoreBillingAddress { get; private set; }
    public DateOnly FiscalYearEnd { get; private set; }
    public DateOnly RetainUntil { get; private set; }
    public DateTime ArchivedAt { get; private set; }

    public static FiscalArchiveBillingCharge FromCharge(
        SubscriptionCharge charge,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc)
    {
        FiscalArchiveGuards.ValidateTiming(fiscalYearEnd, retainUntil, charge.CreatedAt, archivedAtUtc);
        return new FiscalArchiveBillingCharge
        {
            Id = Guid.NewGuid(),
            StoreId = charge.StoreId,
            SourceChargeId = charge.Id,
            StoreSubscriptionId = charge.StoreSubscriptionId,
            PlanId = charge.PlanId,
            AmountArs = charge.AmountArs,
            Currency = charge.Currency,
            ProviderPaymentId = charge.ProviderPaymentId,
            Status = charge.Status,
            SourceCreatedAt = charge.CreatedAt,
            StoreCuit = storeCuit,
            StoreLegalName = storeLegalName,
            StoreBillingAddress = storeBillingAddress,
            FiscalYearEnd = fiscalYearEnd,
            RetainUntil = retainUntil,
            ArchivedAt = DateTime.SpecifyKind(archivedAtUtc, DateTimeKind.Utc),
        };
    }
}
