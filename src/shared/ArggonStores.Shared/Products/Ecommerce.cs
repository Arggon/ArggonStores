using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ArggonStores.Shared.Products;

/// <summary>Product information displayed on the public storefront.</summary>
public record StorefrontProductDto
{
    /// <summary>Unique identifier for the product.</summary>
    public Guid Id { get; init; }
    /// <summary>Product barcode.</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Optional product description.</summary>
    public string? Description { get; init; }
    /// <summary>Current selling price.</summary>
    public decimal Price { get; init; }
    /// <summary>Tax rate applied to the product.</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Unit of measure for the product.</summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Identifier of the assigned category.</summary>
    public Guid? CategoryId { get; init; }
    /// <summary>Display name of the assigned category.</summary>
    public string? CategoryName { get; init; }
    /// <summary>Current stock available for purchase.</summary>
    public decimal AvailableStock { get; init; }
    /// <summary>Whether the product is currently in stock.</summary>
    public bool InStock { get; init; }
    /// <summary>
    /// True when the product is perishable / not returnable: the storefront shows the
    /// buyer-facing withdrawal-exemption notice (Disp. 954/2025 art. 3.d, CCyC art. 1.116).
    /// </summary>
    public bool Perishable { get; init; }
    /// <summary>
    /// Product images in carousel order; the first one is the primary image that the
    /// storefront listing renders. Empty when the product has no images.
    /// </summary>
    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}

/// <summary>Category displayed as a filter option on the public storefront.</summary>
public record StorefrontCategoryDto
{
    /// <summary>Unique identifier for the category.</summary>
    public Guid Id { get; init; }
    /// <summary>Display name of the category.</summary>
    public string Name { get; init; } = string.Empty;
}

/// <summary>Product and quantity pair for a shopping cart line.</summary>
public record CartLineRequest
{
    /// <summary>Identifier of the product to add.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Quantity of the product.</summary>
    public decimal Quantity { get; init; }
}

/// <summary>Request to create or update a shopping cart.</summary>
public record CreateOrUpdateCartRequest
{
    /// <summary>Existing cart identifier for updates, or null for a new cart.</summary>
    public Guid? CartId { get; init; }
    /// <summary>Optional customer email for the cart.</summary>
    public string? CustomerEmail { get; init; }
    /// <summary>Cart line items.</summary>
    [Required]
    [MinLength(1)]
    public List<CartLineRequest> Items { get; init; } = [];
}

/// <summary>Individual item within an ecommerce order.</summary>
public record EcommerceOrderItemDto
{
    /// <summary>Identifier of this order line.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the ordered product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Display name of the product at the time of order.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Barcode of the product at the time of order.</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Unit price at which the product was ordered.</summary>
    public decimal UnitPrice { get; init; }
    /// <summary>Quantity ordered.</summary>
    public decimal Quantity { get; init; }
    /// <summary>
    /// Units already restored to inventory for this line (#749). Omitted when zero so
    /// customer-facing payloads stay unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public decimal QuantityRestored { get; init; }
    /// <summary>Tax rate applied to this line item.</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Subtotal for this line before tax.</summary>
    public decimal LineSubTotal { get; init; }
    /// <summary>Tax amount for this line.</summary>
    public decimal LineTaxTotal { get; init; }
    /// <summary>Total amount for this line (subtotal + tax).</summary>
    public decimal LineTotal { get; init; }
}

/// <summary>Complete ecommerce order details returned by the API.</summary>
public record EcommerceOrderDto
{
    /// <summary>Unique identifier for the order.</summary>
    public Guid Id { get; init; }
    /// <summary>Identifier of the source shopping cart.</summary>
    public Guid SourceCartId { get; init; }
    /// <summary>Customer's full name.</summary>
    public string CustomerName { get; init; } = string.Empty;
    /// <summary>Customer's email address.</summary>
    public string CustomerEmail { get; init; } = string.Empty;
    /// <summary>Customer's phone number.</summary>
    public string? CustomerPhone { get; init; }
    /// <summary>Fulfillment method (e.g. Pickup, Delivery).</summary>
    public string FulfillmentMethod { get; init; } = string.Empty;
    /// <summary>First line of the shipping address.</summary>
    public string? ShippingAddressLine1 { get; init; }
    /// <summary>Second line of the shipping address.</summary>
    public string? ShippingAddressLine2 { get; init; }
    /// <summary>City for shipping.</summary>
    public string? City { get; init; }
    /// <summary>State or province for shipping.</summary>
    public string? StateOrProvince { get; init; }
    /// <summary>Postal code for shipping.</summary>
    public string? PostalCode { get; init; }
    /// <summary>Optional order notes or instructions.</summary>
    public string? Notes { get; init; }
    /// <summary>Token for anonymous order access without authentication.</summary>
    public string? OrderToken { get; init; }
    /// <summary>#885: Mercado Pago is still reviewing a payment for this order (storefront status lookup only).</summary>
    public bool PaymentInReview { get; init; }
    /// <summary>Order subtotal before taxes.</summary>
    public decimal SubTotal { get; init; }
    /// <summary>Total tax amount.</summary>
    public decimal TaxTotal { get; init; }
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Order status (e.g. Pending, Confirmed, Shipped).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Payment status (e.g. Unpaid, Paid, Refunded).</summary>
    public string PaymentStatus { get; init; } = string.Empty;
    /// <summary>Date and time the order was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Date and time the order was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
    /// <summary>Date and time the order was paid, if applicable.</summary>
    public DateTimeOffset? PaidAt { get; init; }
    /// <summary>Name of the staff member who processed the order.</summary>
    public string? ProcessedBy { get; init; }
    /// <summary>How the customer pays: "Card" (MercadoPago online, default) or
    /// "Cash" (collected at the counter on Pickup orders).</summary>
    public string PaymentMethod { get; init; } = "Card";
    /// <summary>Items included in the order.</summary>
    public List<EcommerceOrderItemDto> Items { get; init; } = [];

    // Staff-only fields (#758). They are null/false on customer-facing responses and are
    // omitted from the JSON there, so anonymous and customer payloads never carry payment ids
    // or attention state (#790 P3-3).

    /// <summary>
    /// Staff-only (#758): why the order needs a Manager's attention ("None", "RefundRequired",
    /// "DoubleCharge", "Refunded", "ChargedBack", "InMediation", "PartialRefund"). Null (omitted)
    /// on customer-facing responses.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AttentionReason { get; init; }
    /// <summary>Staff-only (#758): true while the reason is set and not yet resolved.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NeedsAttention { get; init; }
    /// <summary>Staff-only (#758): when the current reason was raised.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? AttentionRaisedAt { get; init; }
    /// <summary>Staff-only (#758): when a Manager marked the flag as resolved.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? AttentionResolvedAt { get; init; }
    /// <summary>Staff-only (#758): when the order's stock was restored (refund/chargeback).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StockRestoredAt { get; init; }
    /// <summary>Staff-only (#758): every MercadoPago payment recorded on the order. Null (omitted) on customer-facing responses.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<OrderPaymentDto>? Payments { get; init; }
}

/// <summary>One MercadoPago payment recorded on an order (staff-only, #758).</summary>
public record OrderPaymentDto
{
    /// <summary>MercadoPago payment id, or null when no payment was bound yet.</summary>
    public string? PaymentId { get; init; }
    /// <summary>Amount charged.</summary>
    public decimal Amount { get; init; }
    /// <summary>Normalized payment status (e.g. "Paid", "Refunded").</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Raw MercadoPago status (e.g. "approved", "charged_back").</summary>
    public string? ProviderStatus { get; init; }
}

/// <summary>One append-only attention history row of an order (staff-only, #783).</summary>
public record OrderAttentionHistoryDto
{
    /// <summary>Most recent rows the API returns per order; a full page means older rows may be hidden (#851).</summary>
    public const int Limit = 200;

    /// <summary>"Raised" or "Resolved".</summary>
    public string Event { get; init; } = string.Empty;
    /// <summary>The reason raised or resolved (same names as EcommerceOrderDto.AttentionReason).</summary>
    public string Reason { get; init; } = string.Empty;
    /// <summary>Store admins (Manager) only: MercadoPago payment id that triggered a raise. Never sent to other staff.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PaymentId { get; init; }
    /// <summary>When it happened (UTC).</summary>
    public DateTimeOffset At { get; init; }
    /// <summary>Store admins (Manager) only: user who resolved it. Never sent to other staff.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ResolvedByUserId { get; init; }
    /// <summary>Store admins (Manager) only: full name of the user who resolved it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResolvedByName { get; init; }
}

/// <summary>Count of orders with an active attention flag (#758).</summary>
public record OrderAttentionCountDto
{
    /// <summary>Orders that still need a Manager's attention.</summary>
    public int Count { get; init; }
}

/// <summary>Request payload for creating a new ecommerce order from a cart.</summary>
public record CreateOrderRequest
{
    /// <summary>Identifier of the cart to convert into an order.</summary>
    public Guid CartId { get; init; }
    /// <summary>Customer's full name.</summary>
    public string CustomerName { get; init; } = string.Empty;
    /// <summary>Customer's email address.</summary>
    public string CustomerEmail { get; init; } = string.Empty;
    /// <summary>Customer's phone number.</summary>
    public string? CustomerPhone { get; init; }
    /// <summary>Fulfillment method (e.g. Pickup, Delivery).</summary>
    public string FulfillmentMethod { get; init; } = string.Empty;
    /// <summary>How the customer pays (task-pickup-cash-payment): "Card" is the
    /// MercadoPago online flow (default), "Cash" is collected at the counter on
    /// Pickup orders.</summary>
    public string PaymentMethod { get; init; } = "Card";
    /// <summary>First line of the shipping address.</summary>
    public string? ShippingAddressLine1 { get; init; }
    /// <summary>Second line of the shipping address.</summary>
    public string? ShippingAddressLine2 { get; init; }
    /// <summary>City for shipping.</summary>
    public string? City { get; init; }
    /// <summary>State or province for shipping.</summary>
    public string? StateOrProvince { get; init; }
    /// <summary>Postal code for shipping.</summary>
    public string? PostalCode { get; init; }
    /// <summary>Optional order notes or instructions.</summary>
    public string? Notes { get; init; }
}

/// <summary>Public-facing subset of order details for storefront display.</summary>
public record PublicOrderDto
{
    /// <summary>Unique identifier for the order.</summary>
    public Guid Id { get; init; }
    /// <summary>Order status (e.g. Pending, Confirmed, Shipped).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Payment status (e.g. Unpaid, Paid, Refunded).</summary>
    public string PaymentStatus { get; init; } = string.Empty;
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Date and time the order was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Date and time the order was paid, if applicable.</summary>
    public DateTimeOffset? PaidAt { get; init; }
    /// <summary>Items included in the order.</summary>
    public List<EcommerceOrderItemDto> Items { get; init; } = [];
    /// <summary>#885: Mercado Pago is still reviewing a payment for this order; no retry offered.</summary>
    public bool PaymentInReview { get; init; }
}

/// <summary>Public-facing shopping cart details returned by the storefront API.</summary>
public record PublicCartDto
{
    /// <summary>Unique identifier for the cart.</summary>
    public Guid Id { get; init; }
    /// <summary>Cart subtotal before taxes.</summary>
    public decimal SubTotal { get; init; }
    /// <summary>Total tax amount.</summary>
    public decimal TaxTotal { get; init; }
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Date and time the cart was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Date and time the cart was last updated.</summary>
    public DateTimeOffset UpdatedAt { get; init; }
    /// <summary>Items in the cart.</summary>
    public List<EcommerceCartItemDto> Items { get; init; } = [];
}

/// <summary>Individual item within a shopping cart.</summary>
public record EcommerceCartItemDto
{
    /// <summary>Identifier of the product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Display name of the product.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Barcode of the product.</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Unit price of the product.</summary>
    public decimal UnitPrice { get; init; }
    /// <summary>Quantity of the product.</summary>
    public decimal Quantity { get; init; }
    /// <summary>
    /// Unit type of the product ("Unit" or "Weight"), populated from the product by the server.
    /// Populated server-side from the product, scoped to the cart's store. If the product
    /// was deleted, deactivated, or delisted from the store between the cart write and the
    /// read, the line falls back to "Unit" (display-only default; the line's persisted
    /// price and totals are unchanged).
    /// </summary>
    public string UnitType { get; init; } = string.Empty;
    /// <summary>Tax rate applied to this line item.</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Subtotal for this line before tax.</summary>
    public decimal LineSubTotal { get; init; }
    /// <summary>Tax amount for this line.</summary>
    public decimal LineTaxTotal { get; init; }
    /// <summary>Total amount for this line (subtotal + tax).</summary>
    public decimal LineTotal { get; init; }
}

/// <summary>Order response for anonymous customers, including access token.</summary>
public record AnonymousOrderResponseDto
{
    /// <summary>Unique identifier for the order.</summary>
    public Guid Id { get; init; }
    /// <summary>Token for anonymous order access without authentication.</summary>
    public string? OrderToken { get; init; }
    /// <summary>Order status (e.g. Pending, Confirmed, Shipped).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Payment status (e.g. Unpaid, Paid, Refunded).</summary>
    public string PaymentStatus { get; init; } = string.Empty;
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Date and time the order was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>How the customer chose to pay (task-pickup-cash-payment):
    /// Card = MercadoPago online, Cash = collected at the store counter.
    /// Default Card keeps legacy payloads deserializing as online orders.</summary>
    public string PaymentMethod { get; init; } = "Card";
}

/// <summary>
/// Body of <c>POST orders/{id}/attention/resolve</c> (#790 P2-1): the flag the Manager saw.
/// The server rejects the resolve with 409 when the active flag no longer matches.
/// </summary>
public record ResolveAttentionRequest
{
    public string ExpectedReason { get; init; } = string.Empty;
    public DateTimeOffset? ExpectedRaisedAt { get; init; }

    /// <summary>
    /// Optional returned lines when resolving a PartialRefund attention item (#749 option B).
    /// Null or empty restores nothing (default). Ignored for other reasons (server rejects
    /// non-empty picks on non-PartialRefund resolves).
    /// </summary>
    public List<PartialRefundStockRestoreLine>? StockRestores { get; init; }
}

/// <summary>One order line and quantity to restore when resolving a PartialRefund (#749).</summary>
public record PartialRefundStockRestoreLine
{
    /// <summary>EcommerceOrderItem.Id of the returned line.</summary>
    public Guid OrderItemId { get; init; }
    /// <summary>Units to restore; must be &gt; 0 and ≤ remaining unrestored on that line.</summary>
    public decimal Quantity { get; init; }
}
