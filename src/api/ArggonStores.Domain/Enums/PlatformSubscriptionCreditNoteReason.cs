namespace ArggonStores.Domain.Enums;

/// <summary>Why a platform NC C was issued (design-974 §9.2).</summary>
public enum PlatformSubscriptionCreditNoteReason
{
    Refund = 0,
    Arrepentimiento = 1,
    Chargeback = 2,
    Other = 3,
}
