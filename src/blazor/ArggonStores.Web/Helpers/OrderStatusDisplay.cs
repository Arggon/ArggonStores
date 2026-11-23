namespace ArggonStores.Web.Helpers;








public static class OrderStatusDisplay
{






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






    public static string GetPaymentStatusBadgeClass(string? status)
    {
        return status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "bg-secondary/10 text-secondary",
            "paid" => "bg-primary-fixed text-on-primary-fixed",
            _ => "bg-surface-container text-on-surface-variant"
        };
    }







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
