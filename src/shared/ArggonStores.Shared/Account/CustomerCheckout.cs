using ArggonStores.Shared.Products;

namespace ArggonStores.Shared.Account;


public record CustomerAddressDto
{

    public Guid Id { get; init; }

    public string Label { get; init; } = string.Empty;

    public string Line1 { get; init; } = string.Empty;

    public string? Line2 { get; init; }

    public string City { get; init; } = string.Empty;

    public string StateOrProvince { get; init; } = string.Empty;

    public string? PostalCode { get; init; }

    public bool IsDefault { get; init; }
}


public record CustomerAddressRequest
{

    public string Label { get; init; } = string.Empty;

    public string Line1 { get; init; } = string.Empty;

    public string? Line2 { get; init; }

    public string City { get; init; } = string.Empty;

    public string StateOrProvince { get; init; } = string.Empty;

    public string? PostalCode { get; init; }

    public bool IsDefault { get; init; }
}


public record CustomerOrderDto
{

    public Guid Id { get; init; }

    public Guid StoreId { get; init; }

    public string StoreName { get; init; } = string.Empty;

    public string StoreSubdomain { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public string PaymentStatus { get; init; } = string.Empty;

    public decimal Total { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}







public record CustomerOrderDetailDto
{

    public bool PaymentInReview { get; init; }

    public Guid Id { get; init; }

    public Guid StoreId { get; init; }

    public string StoreName { get; init; } = string.Empty;

    public string StoreSubdomain { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public string PaymentStatus { get; init; } = string.Empty;


    public string PaymentMethod { get; init; } = "Card";

    public string FulfillmentMethod { get; init; } = string.Empty;

    public string? ShippingAddressLine1 { get; init; }

    public string? ShippingAddressLine2 { get; init; }

    public string? City { get; init; }

    public string? StateOrProvince { get; init; }

    public string? PostalCode { get; init; }

    public decimal SubTotal { get; init; }

    public decimal TaxTotal { get; init; }

    public decimal Total { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? PaidAt { get; init; }

    public List<EcommerceOrderItemDto> Items { get; init; } = [];
}
