namespace ArggonStores.Domain.Exceptions;







public class PaymentAfterCancellationException : Exception
{
    public const string RefundRequiredMarker = "RefundRequired";

    public PaymentAfterCancellationException(Guid orderId, string? providerReference)
        : base($"Payment approved after order {orderId} was cancelled or expired; it needs a refund.")
    {
        OrderId = orderId;
        ProviderReference = providerReference;
    }

    public Guid OrderId { get; }

    public string? ProviderReference { get; }
}
