namespace ArggonStores.Application.Payments;









public sealed record PaymentRetryPolicy(TimeSpan Window)
{
    public const string ExpiredMessage = "Se venció el tiempo para pagar este pedido. Hacé un pedido nuevo.";

    public const string InReviewMessage = "Mercado Pago está revisando tu pago. Esperá a que se confirme antes de volver a intentar.";


    public const int DefaultCardTtlMinutes = 60;

    public static PaymentRetryPolicy Default { get; } = new(TimeSpan.FromMinutes(DefaultCardTtlMinutes));


    public DateTimeOffset DeadlineFor(DateTime orderCreatedAtUtc)
        => new DateTimeOffset(DateTime.SpecifyKind(orderCreatedAtUtc, DateTimeKind.Utc)) + Window;
}
