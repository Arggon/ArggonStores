using System.ComponentModel.DataAnnotations;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Shared.Payment;

/// <summary>Request payload for processing a card payment via MercadoPago.</summary>
public record CardPaymentRequest
{
    /// <summary>MercadoPago card token obtained from the frontend.</summary>
    [Required]
    [RegularExpression(@".*\S.*")]
    public string Token { get; init; } = string.Empty;
    /// <summary>MercadoPago payment method ID (e.g. visa, master).</summary>
    [Required]
    [RegularExpression(@".*\S.*")]
    public string PaymentMethodId { get; init; } = string.Empty;
    /// <summary>Number of installments for the payment.</summary>
    public int Installments { get; init; }
    /// <summary>MercadoPago issuer ID for the card.</summary>
    public string? IssuerId { get; init; }
    /// <summary>Payer email address.</summary>
    public string? PayerEmail { get; init; }
    /// <summary>Total amount to charge.</summary>
    [Range(0.01, 99999999.99)]
    public decimal Amount { get; init; }
    /// <summary>Client-generated unique identifier for idempotency.</summary>
    public Guid ExternalId { get; init; }
    /// <summary>Items included in the sale.</summary>
    [Required]
    [MinLength(1)]
    public List<SaleItemRequest> Items { get; init; } = [];
    /// <summary>Customer from the store's Clientes list; null means "Consumidor Final".</summary>
    public Guid? CustomerId { get; init; }
}

/// <summary>Response returned after processing a card payment.</summary>
public record CardPaymentResponse
{
    /// <summary>Whether the payment and sale were processed successfully.</summary>
    public bool Success { get; init; }
    /// <summary>The created sale, if successful.</summary>
    public SaleResponse? Sale { get; init; }
    /// <summary>MercadoPago payment ID.</summary>
    public long? PaymentId { get; init; }
    /// <summary>MercadoPago status detail (e.g. accredited).</summary>
    public string? StatusDetail { get; init; }
    /// <summary>Error message if the payment failed.</summary>
    public string? ErrorMessage { get; init; }
}
