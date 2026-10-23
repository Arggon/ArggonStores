namespace ArggonStores.Domain.Enums;

/// <summary>
/// Why an order needs a Manager's attention (#759, shared with #749 and #758).
/// Stored as int; values are fixed and never renumbered. Severity is NOT the numeric
/// value: see <see cref="OrderAttentionReasonExtensions.Severity"/>.
/// </summary>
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
    /// <summary>
    /// PM precedence (#759): ChargedBack &gt; Refunded &gt; DoubleCharge &gt; RefundRequired
    /// &gt; InMediation &gt; PartialRefund. When a new reason arrives the order keeps the
    /// more severe one; every raised reason is still written to the audit log.
    /// </summary>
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
