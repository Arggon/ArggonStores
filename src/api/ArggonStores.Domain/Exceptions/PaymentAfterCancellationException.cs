namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// An approved payment arrived for an order that was already cancelled or expired
/// (#746). The order stays Cancelled, no sale is created and stock is untouched; the
/// payment transaction is recorded as Paid and the payment needs a refund. Terminal:
/// webhook processing never retries it.
/// </summary>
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
