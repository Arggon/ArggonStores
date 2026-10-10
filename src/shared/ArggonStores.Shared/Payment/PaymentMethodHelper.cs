namespace ArggonStores.Shared.Payment;

/// <summary>
/// Canonical Spanish labels for payment methods, shared by the Blazor UI
/// (badges, receipt view) and the API-side receipt PDF so every surface
/// renders the same vocabulary instead of leaking the raw enum name
/// (bug-receipt-cash-label-spanish).
/// </summary>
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
