namespace ArggonStores.Application.Payments;

public class MercadoPagoPreferenceItem
{
    public string ExternalId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public decimal UnitPrice { get; init; }
    public int Quantity { get; init; }
}

public class MercadoPagoPreferenceRequest
{
    public string ExternalReference { get; init; } = string.Empty;
    public IReadOnlyList<MercadoPagoPreferenceItem> Items { get; init; } = [];
    public string? PayerFirstName { get; init; }
    public string? PayerSurname { get; init; }

    /// <summary>
    /// Storefront order whose status page MP sends the shopper back to (#884). When
    /// null (POS, account pay-now), no storefront back_urls are sent.
    /// </summary>
    public MercadoPagoStorefrontReturn? StorefrontReturn { get; init; }

    /// <summary>
    /// Account order whose detail page (/account/orders/{id}) MP sends the shopper back
    /// to after the account "Pagar ahora" flow (#892). Ignored when
    /// <see cref="StorefrontReturn"/> is set.
    /// </summary>
    public Guid? AccountReturnOrderId { get; init; }

    /// <summary>
    /// When set, the preference is sent with expires=true and expiration_date_to at this
    /// instant (order preferences, #885). Null (POS) sends no expiration.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; init; }
}

/// <param name="StoreSubdomain">Subdomain of the store that owns the order.</param>
/// <param name="OrderId">The order the shopper returns to.</param>
public sealed record MercadoPagoStorefrontReturn(string StoreSubdomain, Guid OrderId);

public class MercadoPagoPreferenceResult
{
    public string InitPoint { get; init; } = string.Empty;
    public string PreferenceId { get; init; } = string.Empty;
}

public class MercadoPagoCardPaymentRequest
{
    public string Token { get; init; } = string.Empty;
    public string PaymentMethodId { get; init; } = string.Empty;
    public int Installments { get; init; }
    public string? IssuerId { get; init; }
    public string? PayerEmail { get; init; }
    public decimal Amount { get; init; }
    public string ExternalReference { get; init; } = string.Empty;
}

public class MercadoPagoCardPaymentResult
{
    public bool Success { get; init; }
    public long? PaymentId { get; init; }
    public string? StatusDetail { get; init; }
    public string? ErrorMessage { get; init; }
}
