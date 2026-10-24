namespace ArggonStores.Application.Payments;

/// <summary>
/// #885: how long after placing an order a shopper may retry a rejected or cancelled
/// MercadoPago payment ("Pagar ahora"). Matches the card stock-reservation TTL
/// (Orders:Reservation:CardTtlMinutes), so a retry never outlives the window a
/// pending order would have kept its stock.
/// </summary>
public sealed record PaymentRetryPolicy(TimeSpan Window)
{
    public const string ExpiredMessage = "Se venció el tiempo para pagar este pedido. Hacé un pedido nuevo.";

    public static PaymentRetryPolicy Default { get; } = new(TimeSpan.FromMinutes(60));
}
