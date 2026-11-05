namespace ArggonStores.Domain.Enums;

/// <summary>#1210 automatic arrepentimiento MP refund attempt state machine.</summary>
public enum SubscriptionChargeRefundAttemptStatus
{
    Pending = 0,
    Requested = 1,
    Succeeded = 2,
    Failed = 3,
    Unknown = 4,
}
