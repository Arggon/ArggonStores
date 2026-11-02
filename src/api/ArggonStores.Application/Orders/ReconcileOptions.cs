namespace ArggonStores.Application.Orders;

/// <summary>
/// Mercado Pago shopper-order reconcile job (#748 / 748b). Default off until Gonzalo OK.
/// Exactly-once guard is <c>LockStatusForUpdateAsync</c> + <c>IX_Sales_OrderId</c> +
/// already-Paid as success — <c>EcommerceOrder</c> has no xmin concurrency token.
/// </summary>
public sealed class ReconcileOptions
{
    public const string SectionName = "Reconcile";

    /// <summary>Master switch. Off in prod until enablement sign-off.</summary>
    public bool Enabled { get; set; }

    /// <summary>Search + verify + log only; never call <c>UpdatePaymentStatusAsync</c>.</summary>
    public bool DryRun { get; set; }

    /// <summary>Only PendingPayment Card orders older than this (default 30 minutes).</summary>
    public int PendingMinAgeMinutes { get; set; } = 30;

    /// <summary>Ignore PendingPayment Card older than this (default 14 days).</summary>
    public int MaxPendingAgeDays { get; set; } = 14;

    /// <summary>How often the hosted service wakes (default 15 minutes). AppHost pins this in #748c; Enabled stays false until Gonzalo OK.</summary>
    public int PeriodMinutes { get; set; } = 15;

    /// <summary>MP /v1/payments/search page size.</summary>
    public int PageSize { get; set; } = 50;

    /// <summary>
    /// Soft cap on MercadoPago HTTP calls per store per sweep (search pages + single-payment GETs).
    /// Candidate query uses <c>OrderBy(CreatedAt).Take(this)</c> so we never load all eligible then stop.
    /// </summary>
    public int PerStoreHttpBudget { get; set; } = 20;

    /// <summary>Initial delay before the first sweep (seconds).</summary>
    public int InitialDelaySeconds { get; set; } = 60;
}
