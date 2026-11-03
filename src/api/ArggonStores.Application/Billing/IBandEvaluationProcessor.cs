namespace ArggonStores.Application.Billing;

/// <summary>#973 Slice 5 daily band evaluation + due apply (RunAs store writes).</summary>
public interface IBandEvaluationProcessor
{
    /// <summary>
    /// Recompute volume/suggested, notice upgrades, count downgrade cycles, and apply due pending
    /// plan flips. MP amount PUT happens after the short DB txn (Data D6).
    /// </summary>
    Task ProcessStoreAsync(
        Guid storeId,
        DateTime nowUtc,
        decimal? volumeOverrideArs = null,
        CancellationToken cancellationToken = default);
}
