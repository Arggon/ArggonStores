namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// A MercadoPago payment id is already recorded on another PaymentTransaction (global
/// unique index on (Provider, ProviderPaymentId), #759). Terminal for webhook
/// processing: the losing insert is rejected cleanly, never a 500 or a duplicate row.
/// </summary>
public class DuplicateProviderPaymentException : Exception
{
    public DuplicateProviderPaymentException(string? providerPaymentId, Exception? innerException = null)
        : base($"MercadoPago payment {providerPaymentId} is already recorded on another payment transaction.", innerException)
    {
        ProviderPaymentId = providerPaymentId;
    }

    public string? ProviderPaymentId { get; }
}
