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

/// <summary>One page from <c>GET /v1/payments/search</c>.</summary>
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

    /// <summary>
    /// Search payments for <paramref name="orderId"/> as <c>external_reference</c> using that store's token.
    /// One HTTP call (counts toward the reconcile per-store budget). Throws
    /// <see cref="MercadoPagoRateLimitedException"/> on HTTP 429.
    /// </summary>
    Task<MercadoPagoPaymentSearchPage> SearchByExternalReferenceAsync(
        Guid storeId,
        Guid orderId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default);
}
