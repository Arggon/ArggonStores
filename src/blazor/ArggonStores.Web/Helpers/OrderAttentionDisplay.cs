namespace ArggonStores.Web.Helpers;






public static class OrderAttentionDisplay
{






    public static string GetSeverity(string? reason) => reason?.Trim().ToLowerInvariant() switch
    {
        "inmediation" => "warning",
        "refunded" or "chargedback" or "partialrefund" => "info",
        _ => "danger",
    };







    public static string GetBannerClasses(string? reason) => GetSeverity(reason) switch
    {
        "warning" => "border-on-warning-container/40 bg-warning-container text-on-warning-container",
        "info" => "border-on-primary-fixed/30 bg-primary-fixed text-on-primary-fixed",
        _ => "border-error/40 bg-error-container text-error",
    };


    public static string GetBadgeClasses(string? reason) => GetSeverity(reason) switch
    {
        "warning" => "bg-warning-container text-on-warning-container",
        "info" => "bg-primary-fixed text-on-primary-fixed",
        _ => "bg-error text-on-error",
    };





    public static bool ShowRowBadge(ArggonStores.Shared.Products.EcommerceOrderDto order) =>
        order.NeedsAttention
        && !string.Equals(GetBadgeLabel(order.AttentionReason), OrderStatusDisplay.GetOrderStatusLabel(order.Status), StringComparison.OrdinalIgnoreCase);


    public static string GetFilterLabel(int count) => count switch
    {
        <= 0 => "Necesita atención",
        1 => "Necesita atención, 1 pedido",
        _ => $"Necesita atención, {count} pedidos",
    };


    public const string ResolvedToastMessage = "Pedido marcado como resuelto";


    public const string ResolveConflictMessage =
        "La alerta de este pedido cambió mientras la veías. Actualizá el pedido para ver la alerta actual antes de resolverla.";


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







    public static string GetBannerMessage(string? reason, string? status = null, bool canMutateCatalog = true)
    {
        var normalizedReason = reason?.Trim().ToLowerInvariant();
        if (normalizedReason is "refunded" or "chargedback")
        {
            return GetReversalBannerMessage(normalizedReason == "chargedback", status?.Trim().ToLowerInvariant());
        }

        return GetDefaultBannerMessage(normalizedReason, canMutateCatalog);
    }




    private static string GetReversalBannerMessage(bool chargedBack, string? status)
    {
        var what = chargedBack

            ? (status is "paid" or "fulfilled" or "cancelled"
                ? "Contracargo: el cliente desconoció un pago en Mercado Pago."
                : "Contracargo: el cliente desconoció el pago en Mercado Pago.")
            : "Pago reembolsado en Mercado Pago.";
        var rest = status switch
        {
            "refunded" => "El pedido pasó a «Reembolsado» y el stock se repuso.",
            "paid" => "El pedido sigue en «Pagada» porque otro pago lo cubre; el stock no cambió.",
            "fulfilled" => "El pedido ya estaba en «Completada»: no cambió de estado ni se repuso stock. Revisalo a mano.",
            "cancelled" => chargedBack
                ? "El pedido ya estaba en «Anulada», así que no cambia de estado; revisá el reclamo en Mercado Pago."
                : "El pedido ya estaba en «Anulada», así que no cambia de estado. No hace falta hacer nada más.",
            _ => chargedBack ? "Revisá el pedido." : "Revisá el estado del pedido.",
        };
        return $"{what} {rest}";
    }

    private static string GetDefaultBannerMessage(string? reason, bool canMutateCatalog = true) => reason switch
    {
        "refundrequired" => "Pedido cancelado con pago aprobado: reembolsalo en Mercado Pago.",
        "doublecharge" => "Cobro duplicado: el cliente pagó más de una vez. Reembolsá el pago que sobra en Mercado Pago.",
        "inmediation" => "Pago en mediación en Mercado Pago: respondé el reclamo desde tu cuenta de Mercado Pago.",
        "partialrefund" when !canMutateCatalog =>


            "Reembolso parcial en Mercado Pago: la mercadería devuelta se podrá reponer cuando la tienda salga del modo restringido y marques la alerta como resuelta.",
        "partialrefund" => "Reembolso parcial en Mercado Pago: si te devolvieron mercadería, elegí qué reponer al marcar como resuelto. Si no elegís nada, se resuelve la alerta sin tocar el stock.",
        _ => "Este pedido necesita tu atención."
    };


    public static string GetRefundedReasonLabel(string? reason) =>
        string.Equals(reason?.Trim(), "ChargedBack", StringComparison.OrdinalIgnoreCase)
            ? "Contracargo"
            : "Reembolso";
}
