namespace ArggonStores.Application.Payments;

public sealed class MercadoPagoPaymentDetails
{

    public string? Id { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? ExternalReference { get; init; }
    public decimal? TransactionAmount { get; init; }

    public decimal? TransactionAmountRefunded { get; init; }
    public string? CurrencyId { get; init; }

    public string? StatusDetail { get; init; }

    public DateTime? DateLastUpdated { get; init; }

    public string? CollectorId { get; init; }
}


public sealed class MercadoPagoPaymentSearchPage
{
    public IReadOnlyList<MercadoPagoPaymentDetails> Results { get; init; } = Array.Empty<MercadoPagoPaymentDetails>();
    public int Total { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; }
}

public interface IMercadoPagoPaymentReader
{
    Task<MercadoPagoPaymentDetails?> GetPaymentAsync(Guid storeId, string paymentId, CancellationToken cancellationToken = default);






    Task<MercadoPagoPaymentSearchPage> SearchByExternalReferenceAsync(
        Guid storeId,
        Guid orderId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default);
}
