namespace ArggonStores.Domain.Enums;

/// <summary>
/// Required when <see cref="SubscriptionStatus.AwaitingPaymentMethod"/>; NULL otherwise.
/// Null / unknown at evaluate time → BillingOnly / deny (Security fail-closed).
/// </summary>
public enum SubscriptionAccessMode
{
    EndOfTrialGrace = 0,
    BillingOnly = 1
}
