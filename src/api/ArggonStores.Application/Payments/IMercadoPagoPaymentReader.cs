namespace ArggonStores.Application.Payments;

public sealed class MercadoPagoPaymentDetails
{
    public string Status { get; init; } = string.Empty;
    public string? ExternalReference { get; init; }
}

public interface IMercadoPagoPaymentReader
{
    Task<MercadoPagoPaymentDetails?> GetPaymentAsync(Guid storeId, string paymentId, CancellationToken cancellationToken = default);
}
