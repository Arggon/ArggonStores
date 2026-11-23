namespace ArggonStores.Domain.Enums;






public enum OrderAttentionReason
{
    None = 0,
    RefundRequired = 1,
    DoubleCharge = 2,
    Refunded = 3,
    ChargedBack = 4,
    InMediation = 5,
    PartialRefund = 6
}

public static class OrderAttentionReasonExtensions
{





    public static int Severity(this OrderAttentionReason reason) => reason switch
    {
        OrderAttentionReason.ChargedBack => 6,
        OrderAttentionReason.Refunded => 5,
        OrderAttentionReason.DoubleCharge => 4,
        OrderAttentionReason.RefundRequired => 3,
        OrderAttentionReason.InMediation => 2,
        OrderAttentionReason.PartialRefund => 1,
        _ => 0
    };
}
