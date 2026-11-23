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





    public MercadoPagoStorefrontReturn? StorefrontReturn { get; init; }






    public Guid? AccountReturnOrderId { get; init; }





    public DateTimeOffset? ExpiresAt { get; init; }
}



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
