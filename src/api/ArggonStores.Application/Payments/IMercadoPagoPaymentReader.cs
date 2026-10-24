namespace ArggonStores.Application.Payments;

public sealed class MercadoPagoPaymentDetails
{
    /// <summary>MercadoPago payment id as returned by the provider (not the notification's claim).</summary>
    public string? Id { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? ExternalReference { get; init; }
    public decimal? TransactionAmount { get; init; }
    /// <summary>payment.transaction_amount_refunded (#749): &gt; 0 on a partial or full refund.</summary>
    public decimal? TransactionAmountRefunded { get; init; }
    public string? CurrencyId { get; init; }
    /// <summary>payment.status_detail (#845: part of the provider-state fingerprint).</summary>
    public string? StatusDetail { get; init; }
    /// <summary>payment.date_last_updated (#845: part of the provider-state fingerprint).</summary>
    public DateTime? DateLastUpdated { get; init; }
    /// <summary>MercadoPago account that received the funds (payment.collector_id).</summary>
    public string? CollectorId { get; init; }
}

public interface IMercadoPagoPaymentReader
{
    Task<MercadoPagoPaymentDetails?> GetPaymentAsync(Guid storeId, string paymentId, CancellationToken cancellationToken = default);
}
