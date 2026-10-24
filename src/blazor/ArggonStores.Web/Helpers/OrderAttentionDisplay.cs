namespace ArggonStores.Web.Helpers;

/// <summary>
/// Spanish (voseo) copy for the order needs-attention flag (#758). Reason values mirror
/// the API's <c>OrderAttentionReason</c>; unknown values fall back to a generic label so a
/// future reason never renders blank.
/// </summary>
public static class OrderAttentionDisplay
{
    /// <summary>
    /// Severity (Designer, #790): "danger" when money must still be returned (DoubleCharge,
    /// RefundRequired), "warning" for a pending dispute (InMediation) and "info" when nothing
    /// is left to do or it is informational (Refunded, ChargedBack, PartialRefund). Unknown
    /// values are treated as danger so a new reason is never under-signalled.
    /// </summary>
    public static string GetSeverity(string? reason) => reason?.Trim().ToLowerInvariant() switch
    {
        "inmediation" => "warning",
        "refunded" or "chargedback" or "partialrefund" => "info",
        _ => "danger",
    };

    /// <summary>
    /// Banner colors per severity, all token pairs with WCAG AA text contrast:
    /// error on error-container (#ba1a1a/#ffdad6, about 5.0:1), on-warning-container on
    /// warning-container (#92400e/#fef3c7, about 6.4:1), on-primary-fixed on primary-fixed
    /// (#001a41/#d8e2ff, about 14:1).
    /// </summary>
    public static string GetBannerClasses(string? reason) => GetSeverity(reason) switch
    {
        "warning" => "border-on-warning-container/40 bg-warning-container text-on-warning-container",
        "info" => "border-on-primary-fixed/30 bg-primary-fixed text-on-primary-fixed",
        _ => "border-error/40 bg-error-container text-error",
    };

    /// <summary>Pill colors per severity; the same pill is used in the list rows and the modal.</summary>
    public static string GetBadgeClasses(string? reason) => GetSeverity(reason) switch
    {
        "warning" => "bg-warning-container text-on-warning-container",
        "info" => "bg-primary-fixed text-on-primary-fixed",
        _ => "bg-error text-on-error",
    };

    /// <summary>
    /// False when the status pill already says the same thing (a Refunded order flagged
    /// "Reembolsado"), so the row never shows the word twice (Designer, #790 P2-3).
    /// </summary>
    public static bool ShowRowBadge(ArggonStores.Shared.Products.EcommerceOrderDto order) =>
        order.NeedsAttention
        && !string.Equals(GetBadgeLabel(order.AttentionReason), OrderStatusDisplay.GetOrderStatusLabel(order.Status), StringComparison.OrdinalIgnoreCase);

    /// <summary>Accessible name of the filter toggle: "Necesita atención, N pedidos".</summary>
    public static string GetFilterLabel(int count) => count switch
    {
        <= 0 => "Necesita atención",
        1 => "Necesita atención, 1 pedido",
        _ => $"Necesita atención, {count} pedidos",
    };

    /// <summary>Success toast after a resolve (role=status).</summary>
    public const string ResolvedToastMessage = "Pedido marcado como resuelto";

    /// <summary>Shown when the resolve gets a 409: the flag changed since it was displayed (#790 P2-1).</summary>
    public const string ResolveConflictMessage =
        "La alerta de este pedido cambió mientras la veías. Actualizá el pedido para ver la alerta actual antes de resolverla.";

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

    /// <summary>
    /// Banner headline telling the Manager what happened and what to do. Refund and
    /// chargeback copy depends on the order status (#864): only a Refunded order "quedó
    /// como Reembolsado"; a Paid order (the extra charge of a double payment was reversed)
    /// and a Fulfilled order (no automatic status or stock change) get their own copy.
    /// </summary>
    public static string GetBannerMessage(string? reason, string? status = null)
    {
        var normalizedReason = reason?.Trim().ToLowerInvariant();
        var normalizedStatus = status?.Trim().ToLowerInvariant();
        if (normalizedReason is "refunded" or "chargedback" && normalizedStatus is "paid" or "fulfilled")
        {
            var what = normalizedReason == "refunded"
                ? "Pago reembolsado en Mercado Pago."
                : "Contracargo: el cliente desconoció un pago en Mercado Pago.";
            return normalizedStatus == "paid"
                ? $"{what} El pedido sigue como Pagada porque otro pago lo cubre; el stock no cambió."
                : $"{what} El pedido ya estaba Completada: no cambió de estado ni se repuso stock. Revisalo a mano.";
        }

        return GetDefaultBannerMessage(normalizedReason);
    }

    private static string GetDefaultBannerMessage(string? reason) => reason switch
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
