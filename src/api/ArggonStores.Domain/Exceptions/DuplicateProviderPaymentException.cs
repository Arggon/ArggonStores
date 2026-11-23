namespace ArggonStores.Domain.Exceptions;






public class DuplicateProviderPaymentException : Exception
{
    public DuplicateProviderPaymentException(string? providerPaymentId, Exception? innerException = null)
        : base($"MercadoPago payment {providerPaymentId} is already recorded on another payment transaction.", innerException)
    {
        ProviderPaymentId = providerPaymentId;
    }

    public string? ProviderPaymentId { get; }
}
