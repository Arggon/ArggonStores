namespace ArggonStores.Shared.Payment;







public static class PaymentMethodHelper
{
    public static string GetSpanishLabel(string? paymentMethod) =>
        paymentMethod?.ToUpperInvariant() switch
        {
            "CASH" => "Efectivo",
            "CARD" => "Tarjeta",
            _ => paymentMethod ?? string.Empty
        };
}
