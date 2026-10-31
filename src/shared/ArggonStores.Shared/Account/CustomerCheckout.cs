using ArggonStores.Shared.Products;

namespace ArggonStores.Shared.Account;

/// <summary>A saved shipping address on a customer's profile.</summary>
public record CustomerAddressDto
{
    /// <summary>Unique identifier for the address.</summary>
    public Guid Id { get; init; }
    /// <summary>Short label identifying the address (e.g. "Home", "Work").</summary>
    public string Label { get; init; } = string.Empty;
    /// <summary>First address line (street).</summary>
    public string Line1 { get; init; } = string.Empty;
    /// <summary>Optional second address line (apartment, floor…).</summary>
    public string? Line2 { get; init; }
    /// <summary>City.</summary>
    public string City { get; init; } = string.Empty;
    /// <summary>State or province.</summary>
    public string StateOrProvince { get; init; } = string.Empty;
    /// <summary>Optional postal code.</summary>
    public string? PostalCode { get; init; }
    /// <summary>Whether this is the customer's default address.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>Request payload to create or update a customer's saved address.</summary>
public record CustomerAddressRequest
{
    /// <summary>Short label identifying the address (e.g. "Home", "Work").</summary>
    public string Label { get; init; } = string.Empty;
    /// <summary>First address line (street).</summary>
    public string Line1 { get; init; } = string.Empty;
    /// <summary>Optional second address line (apartment, floor…).</summary>
    public string? Line2 { get; init; }
    /// <summary>City.</summary>
    public string City { get; init; } = string.Empty;
    /// <summary>State or province.</summary>
    public string StateOrProvince { get; init; } = string.Empty;
    /// <summary>Optional postal code.</summary>
    public string? PostalCode { get; init; }
    /// <summary>Whether to make this the customer's default address.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>Order row for the customer's cross-store order history.</summary>
public record CustomerOrderDto
{
    /// <summary>Unique identifier for the order.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the vendor store the order belongs to. Always present: orders are store-scoped at creation.</summary>
    public Guid StoreId { get; init; }
    /// <summary>Display name of the vendor store.</summary>
    public string StoreName { get; init; } = string.Empty;
    /// <summary>Subdomain of the vendor store.</summary>
    public string StoreSubdomain { get; init; } = string.Empty;
    /// <summary>Order status (e.g. PendingPayment, Paid).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Payment status (e.g. Pending, Paid).</summary>
    public string PaymentStatus { get; init; } = string.Empty;
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Date and time the order was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>
/// Detailed view of one of the customer's own orders (order detail page,
/// spec-customer-order-detail-pay-145). Ownership is proven server-side from the
/// session customer; the payload deliberately never carries the anonymous
/// OrderToken — the session IS the access credential here.
/// </summary>
public record CustomerOrderDetailDto
{
    /// <summary>#885: Mercado Pago is still reviewing a payment for this order; no retry offered.</summary>
    public bool PaymentInReview { get; init; }
    /// <summary>Unique identifier for the order.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the vendor store the order belongs to.</summary>
    public Guid StoreId { get; init; }
    /// <summary>Display name of the vendor store.</summary>
    public string StoreName { get; init; } = string.Empty;
    /// <summary>Subdomain of the vendor store.</summary>
    public string StoreSubdomain { get; init; } = string.Empty;
    /// <summary>Order status (e.g. PendingPayment, Paid).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Payment status (e.g. Pending, Paid).</summary>
    public string PaymentStatus { get; init; } = string.Empty;
    /// <summary>How the customer pays: "Card" (MercadoPago online, default) or
    /// "Cash" (collected at the counter on Pickup orders).</summary>
    public string PaymentMethod { get; init; } = "Card";
    /// <summary>Fulfillment method (e.g. Pickup, Delivery).</summary>
    public string FulfillmentMethod { get; init; } = string.Empty;
    /// <summary>First line of the shipping address (Delivery orders).</summary>
    public string? ShippingAddressLine1 { get; init; }
    /// <summary>Second line of the shipping address (Delivery orders).</summary>
    public string? ShippingAddressLine2 { get; init; }
    /// <summary>City for shipping (Delivery orders).</summary>
    public string? City { get; init; }
    /// <summary>State or province for shipping (Delivery orders).</summary>
    public string? StateOrProvince { get; init; }
    /// <summary>Postal code for shipping (Delivery orders).</summary>
    public string? PostalCode { get; init; }
    /// <summary>Order subtotal before taxes.</summary>
    public decimal SubTotal { get; init; }
    /// <summary>Total tax amount.</summary>
    public decimal TaxTotal { get; init; }
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Date and time the order was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Date and time the order was paid, if applicable.</summary>
    public DateTimeOffset? PaidAt { get; init; }
    /// <summary>Items included in the order.</summary>
    public List<EcommerceOrderItemDto> Items { get; init; } = [];
}
