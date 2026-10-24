namespace ArggonStores.Application.Payments;

/// <summary>
/// #885: how long after placing an order a shopper may retry a rejected or cancelled
/// MercadoPago payment ("Pagar ahora"). Matches the card stock-reservation TTL
/// (Orders:Reservation:CardTtlMinutes), so a retry never outlives the window a
/// pending order would have kept its stock. The same deadline (order CreatedAt +
/// Window) is sent to MercadoPago as the preference expiration_date_to, so a saved
/// init_point cannot be paid after the window either (Security P2 on #907).
/// </summary>
public sealed record PaymentRetryPolicy(TimeSpan Window)
{
    public const string ExpiredMessage = "Se venció el tiempo para pagar este pedido. Hacé un pedido nuevo.";

    public const string InReviewMessage = "Mercado Pago está revisando tu pago. Esperá a que se confirme antes de volver a intentar.";

    /// <summary>Default for Orders:Reservation:CardTtlMinutes.</summary>
    public const int DefaultCardTtlMinutes = 60;

    public static PaymentRetryPolicy Default { get; } = new(TimeSpan.FromMinutes(DefaultCardTtlMinutes));

    /// <summary>Last moment the order can be paid online: its creation plus the window.</summary>
    public DateTimeOffset DeadlineFor(DateTime orderCreatedAtUtc)
        => new DateTimeOffset(DateTime.SpecifyKind(orderCreatedAtUtc, DateTimeKind.Utc)) + Window;
}
