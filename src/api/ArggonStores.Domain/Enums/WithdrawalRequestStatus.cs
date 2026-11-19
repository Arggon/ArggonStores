namespace ArggonStores.Domain.Enums;

/// <summary>
/// Lifecycle of a buyer withdrawal/arrepentimiento request (#749 / buyer withdrawal MVP).
/// Stored as int; values are fixed and never renumbered.
/// </summary>
public enum WithdrawalRequestStatus
{
    /// <summary>Buyer submitted the request; the merchant has not been notified yet.</summary>
    Requested = 0,

    /// <summary>Merchant inbox has the request (in-app; email channel pending ACS).</summary>
    MerchantNotified = 1,

    /// <summary>Merchant accepted the withdrawal and must refund / receive the return.</summary>
    Accepted = 2,

    /// <summary>Merchant rejected the request with a recorded reason.</summary>
    Rejected = 3,

    /// <summary>Return in transit back to the merchant.</summary>
    ReturnPending = 4,

    /// <summary>Merchant received the returned goods.</summary>
    ReturnReceived = 5,

    /// <summary>Refund confirmed (webhook reconciliation or merchant attestation).</summary>
    Refunded = 6,

    /// <summary>Closed without refund (expired / cancelled by mutual agreement).</summary>
    Closed = 7
}
