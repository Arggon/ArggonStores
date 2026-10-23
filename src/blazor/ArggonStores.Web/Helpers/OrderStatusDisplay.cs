namespace ArggonStores.Web.Helpers;

/// <summary>
/// Maps backend order and payment status strings to Spanish display labels.
/// All status labels shown to users MUST go through this helper — do not
/// render raw <c>Status</c>/<c>PaymentStatus</c> values inline. Unknown or
/// future status values fall back to the raw string so new enum values
/// never render blank or throw.
/// </summary>
public static class OrderStatusDisplay
{
    /// <summary>
    /// Returns the Spanish label for an <c>EcommerceOrderStatus</c> value
    /// (e.g. "PendingPayment" → "Pendiente de pago"). Comparison is
    /// case-insensitive; unknown or null values fall back to the raw string
    /// (empty string for null).
    /// </summary>
    public static string GetOrderStatusLabel(string? status)
    {
        return status?.Trim().ToLowerInvariant() switch
        {
            "draft" => "Borrador",
            "pendingpayment" => "Pendiente de pago",
            "paid" => "Pagada",
            "cancelled" => "Anulada",
            "failed" => "Fallida",
            "fulfilled" => "Completada",
            "refunded" => "Reembolsado",
            _ => status ?? string.Empty
        };
    }

    /// <summary>
    /// Returns the badge CSS classes for a <c>PaymentStatus</c> value,
    /// mirroring <see cref="GetPaymentStatusLabel"/> (unknown values fall back
    /// to a neutral surface style so new enum values never render unstyled).
    /// </summary>
    public static string GetPaymentStatusBadgeClass(string? status)
    {
        return status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "bg-secondary/10 text-secondary",
            "paid" => "bg-primary-fixed text-on-primary-fixed",
            _ => "bg-surface-container text-on-surface-variant"
        };
    }

    /// <summary>
    /// Returns the Spanish label for a <c>PaymentStatus</c> value
    /// (e.g. "Authorized" → "Autorizado"). Comparison is case-insensitive;
    /// unknown or null values fall back to the raw string (empty string for
    /// null).
    /// </summary>
    public static string GetPaymentStatusLabel(string? status)
    {
        return status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "Pendiente",
            "authorized" => "Autorizado",
            "paid" => "Pagado",
            "failed" => "Fallido",
            "refunded" => "Reembolsado",
            "cancelled" => "Anulado",
            _ => status ?? string.Empty
        };
    }
}
