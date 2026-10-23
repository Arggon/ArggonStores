namespace ArggonStores.Web.Helpers;

/// <summary>
/// Spanish (voseo) copy for the order needs-attention flag (#758). Reason values mirror
/// the API's <c>OrderAttentionReason</c>; unknown values fall back to a generic label so a
/// future reason never renders blank.
/// </summary>
public static class OrderAttentionDisplay
{
    /// <summary>Short badge label for a reason (e.g. "RefundRequired" → "Reembolso pendiente").</summary>
    public static string GetBadgeLabel(string? reason) => reason?.Trim().ToLowerInvariant() switch
    {
        "refundrequired" => "Reembolso pendiente",
        "doublecharge" => "Cobro duplicado",
        "refunded" => "Reembolsado",
        "chargedback" => "Contracargo",
        "inmediation" => "En mediación",
        "partialrefund" => "Reembolso parcial",
        _ => "Necesita atención"
    };

    /// <summary>Banner headline telling the Manager what happened and what to do.</summary>
    public static string GetBannerMessage(string? reason) => reason?.Trim().ToLowerInvariant() switch
    {
        "refundrequired" => "Pedido cancelado con pago aprobado: reembolsalo en Mercado Pago.",
        "doublecharge" => "Cobro duplicado: el cliente pagó más de una vez. Reembolsá el pago que sobra en Mercado Pago.",
        "refunded" => "Pago reembolsado en Mercado Pago. El pedido quedó como Reembolsado.",
        "chargedback" => "Contracargo: el cliente desconoció el pago en Mercado Pago. El pedido quedó como Reembolsado.",
        "inmediation" => "Pago en mediación en Mercado Pago: respondé el reclamo desde tu cuenta de Mercado Pago.",
        "partialrefund" => "Reembolso parcial en Mercado Pago: el stock no se repuso automáticamente, revisá el pedido a mano.",
        _ => "Este pedido necesita tu atención."
    };

    /// <summary>Why a Refunded order was refunded: "reembolso" or "contracargo".</summary>
    public static string GetRefundedReasonLabel(string? reason) =>
        string.Equals(reason?.Trim(), "ChargedBack", StringComparison.OrdinalIgnoreCase)
            ? "Contracargo"
            : "Reembolso";
}
