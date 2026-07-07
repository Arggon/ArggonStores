namespace ArggonStores.Application.DTOs;

public class CardPaymentRequest
{
    public string Token { get; set; } = string.Empty;
    public string PaymentMethodId { get; set; } = string.Empty;
    public int Installments { get; set; }
    public string? IssuerId { get; set; }
    public string? PayerEmail { get; set; }
    public decimal Amount { get; set; }
    public Guid ExternalId { get; set; }
    public List<SaleItemRequest> Items { get; set; } = [];
}

public class CardPaymentResponse
{
    public bool Success { get; set; }
    public SaleResponse? Sale { get; set; }
    public long? PaymentId { get; set; }
    public string? StatusDetail { get; set; }
    public string? ErrorMessage { get; set; }
}
