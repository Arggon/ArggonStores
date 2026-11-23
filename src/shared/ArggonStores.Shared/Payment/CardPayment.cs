using System.ComponentModel.DataAnnotations;
using ArggonStores.Shared.Sales;

namespace ArggonStores.Shared.Payment;


public record CardPaymentRequest
{

    [Required]
    [RegularExpression(@".*\S.*")]
    public string Token { get; init; } = string.Empty;

    [Required]
    [RegularExpression(@".*\S.*")]
    public string PaymentMethodId { get; init; } = string.Empty;

    public int Installments { get; init; }

    public string? IssuerId { get; init; }

    public string? PayerEmail { get; init; }

    [Range(0.01, 99999999.99)]
    public decimal Amount { get; init; }

    public Guid ExternalId { get; init; }

    [Required]
    [MinLength(1)]
    public List<SaleItemRequest> Items { get; init; } = [];

    public Guid? CustomerId { get; init; }
}


public record CardPaymentResponse
{

    public bool Success { get; init; }

    public SaleResponse? Sale { get; init; }

    public long? PaymentId { get; init; }

    public string? StatusDetail { get; init; }

    public string? ErrorMessage { get; init; }
}
