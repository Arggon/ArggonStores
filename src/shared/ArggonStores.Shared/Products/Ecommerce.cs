using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ArggonStores.Shared.Products;


public record StorefrontProductDto
{

    public Guid Id { get; init; }

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public decimal Price { get; init; }

    public decimal TaxRate { get; init; }

    public string UnitType { get; init; } = string.Empty;

    public Guid? CategoryId { get; init; }

    public string? CategoryName { get; init; }

    public decimal AvailableStock { get; init; }

    public bool InStock { get; init; }




    public bool Perishable { get; init; }




    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}


public record StorefrontCategoryDto
{

    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;
}


public record CartLineRequest
{

    public Guid ProductId { get; init; }

    public decimal Quantity { get; init; }
}


public record CreateOrUpdateCartRequest
{

    public Guid? CartId { get; init; }

    public string? CustomerEmail { get; init; }

    [Required]
    [MinLength(1)]
    public List<CartLineRequest> Items { get; init; } = [];
}


public record EcommerceOrderItemDto
{

    public Guid Id { get; init; }

    public Guid ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public string Barcode { get; init; } = string.Empty;

    public decimal UnitPrice { get; init; }

    public decimal Quantity { get; init; }




    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public decimal QuantityRestored { get; init; }

    public decimal TaxRate { get; init; }

    public decimal LineSubTotal { get; init; }

    public decimal LineTaxTotal { get; init; }

    public decimal LineTotal { get; init; }
}


public record EcommerceOrderDto
{

    public Guid Id { get; init; }

    public Guid SourceCartId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string CustomerEmail { get; init; } = string.Empty;

    public string? CustomerPhone { get; init; }

    public string FulfillmentMethod { get; init; } = string.Empty;

    public string? ShippingAddressLine1 { get; init; }

    public string? ShippingAddressLine2 { get; init; }

    public string? City { get; init; }

    public string? StateOrProvince { get; init; }

    public string? PostalCode { get; init; }

    public string? Notes { get; init; }

    public string? OrderToken { get; init; }

    public bool PaymentInReview { get; init; }

    public decimal SubTotal { get; init; }

    public decimal TaxTotal { get; init; }

    public decimal Total { get; init; }

    public string Status { get; init; } = string.Empty;

    public string PaymentStatus { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public string? ProcessedBy { get; init; }


    public string PaymentMethod { get; init; } = "Card";

    public List<EcommerceOrderItemDto> Items { get; init; } = [];










    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AttentionReason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NeedsAttention { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? AttentionRaisedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? AttentionResolvedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StockRestoredAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<OrderPaymentDto>? Payments { get; init; }
}


public record OrderPaymentDto
{

    public string? PaymentId { get; init; }

    public decimal Amount { get; init; }

    public string Status { get; init; } = string.Empty;

    public string? ProviderStatus { get; init; }
}


public record OrderAttentionHistoryDto
{

    public const int Limit = 200;


    public string Event { get; init; } = string.Empty;

    public string Reason { get; init; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PaymentId { get; init; }

    public DateTimeOffset At { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ResolvedByUserId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResolvedByName { get; init; }
}


public record OrderAttentionCountDto
{

    public int Count { get; init; }
}


public record CreateOrderRequest
{

    public Guid CartId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string CustomerEmail { get; init; } = string.Empty;

    public string? CustomerPhone { get; init; }

    public string FulfillmentMethod { get; init; } = string.Empty;



    public string PaymentMethod { get; init; } = "Card";

    public string? ShippingAddressLine1 { get; init; }

    public string? ShippingAddressLine2 { get; init; }

    public string? City { get; init; }

    public string? StateOrProvince { get; init; }

    public string? PostalCode { get; init; }

    public string? Notes { get; init; }
}


public record PublicOrderDto
{

    public Guid Id { get; init; }

    public string Status { get; init; } = string.Empty;

    public string PaymentStatus { get; init; } = string.Empty;

    public decimal Total { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public List<EcommerceOrderItemDto> Items { get; init; } = [];

    public bool PaymentInReview { get; init; }
}


public record PublicCartDto
{

    public Guid Id { get; init; }

    public decimal SubTotal { get; init; }

    public decimal TaxTotal { get; init; }

    public decimal Total { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    public List<EcommerceCartItemDto> Items { get; init; } = [];
}


public record EcommerceCartItemDto
{

    public Guid ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public string Barcode { get; init; } = string.Empty;

    public decimal UnitPrice { get; init; }

    public decimal Quantity { get; init; }







    public string UnitType { get; init; } = string.Empty;

    public decimal TaxRate { get; init; }

    public decimal LineSubTotal { get; init; }

    public decimal LineTaxTotal { get; init; }

    public decimal LineTotal { get; init; }
}


public record AnonymousOrderResponseDto
{

    public Guid Id { get; init; }

    public string? OrderToken { get; init; }

    public string Status { get; init; } = string.Empty;

    public string PaymentStatus { get; init; } = string.Empty;

    public decimal Total { get; init; }

    public DateTimeOffset CreatedAt { get; init; }



    public string PaymentMethod { get; init; } = "Card";
}





public record ResolveAttentionRequest
{
    public string ExpectedReason { get; init; } = string.Empty;
    public DateTimeOffset? ExpectedRaisedAt { get; init; }






    public List<PartialRefundStockRestoreLine>? StockRestores { get; init; }
}


public record PartialRefundStockRestoreLine
{

    public Guid OrderItemId { get; init; }

    public decimal Quantity { get; init; }
}
