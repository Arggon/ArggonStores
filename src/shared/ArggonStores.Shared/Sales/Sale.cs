using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Sales;

/// <summary>Individual item line within a sale response.</summary>
public record SaleItemResponse
{
    /// <summary>Identifier of the sold product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Display name of the product at the time of sale.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Barcode of the product at the time of sale.</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Unit price at which the product was sold.</summary>
    public decimal UnitPrice { get; init; }
    /// <summary>Quantity sold.</summary>
    public decimal Quantity { get; init; }
    /// <summary>Weight sold for weight-based products, if applicable.</summary>
    public decimal? Weight { get; init; }
    /// <summary>Tax rate applied to this line item.</summary>
    public decimal TaxRate { get; init; }
    /// <summary>Total amount for this line (unit price x quantity).</summary>
    public decimal LineTotal { get; init; }
}

/// <summary>Complete sale transaction details returned by the API.</summary>
public record SaleResponse
{
    /// <summary>Unique identifier for the sale.</summary>
    public Guid Id { get; init; }
    /// <summary>Client-generated identifier for idempotency.</summary>
    public Guid ExternalId { get; init; }
    /// <summary>Human-readable receipt number.</summary>
    public string ReceiptNumber { get; init; } = string.Empty;
    /// <summary>Items included in the sale.</summary>
    public List<SaleItemResponse> Items { get; init; } = [];
    /// <summary>Subtotal before taxes.</summary>
    public decimal SubTotal { get; init; }
    /// <summary>Total tax amount.</summary>
    public decimal TaxTotal { get; init; }
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Amount of cash provided by the customer.</summary>
    public decimal CashTendered { get; init; }
    /// <summary>Change returned to the customer.</summary>
    public decimal ChangeGiven { get; init; }
    /// <summary>Name of the cashier who processed the sale.</summary>
    public string CashierName { get; init; } = string.Empty;
    /// <summary>Sale status (e.g. Completed, Cancelled).</summary>
    public string Status { get; init; } = string.Empty;
    /// <summary>Date and time the sale was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Source system of the sale (e.g. POS, Ecommerce).</summary>
    public string? Source { get; init; }
    /// <summary>Payment method used ("Cash" or "Card").</summary>
    public string PaymentMethod { get; init; } = "Cash";
    /// <summary>Identifier of the store where the sale occurred.</summary>
    public Guid? StoreId { get; init; }
    /// <summary>Customer attached at the POS; null means "Consumidor Final".</summary>
    public Guid? CustomerId { get; init; }
    /// <summary>Customer name snapshot at sale time.</summary>
    public string? CustomerName { get; init; }
    /// <summary>Customer DNI/CUIT snapshot at sale time.</summary>
    public string? CustomerDocument { get; init; }
}

/// <summary>Product and quantity pair for creating a sale.</summary>
public record SaleItemRequest
{
    /// <summary>Identifier of the product being sold.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Quantity being sold.</summary>
    public decimal Quantity { get; init; }
    /// <summary>Weight sold for weight-based products, if applicable.</summary>
    public decimal? Weight { get; init; }
}

/// <summary>Request payload for creating a new sale.</summary>
public record CreateSaleRequest
{
    /// <summary>Client-generated unique identifier for idempotency.</summary>
    public Guid ExternalId { get; init; }
    /// <summary>Items included in the sale.</summary>
    [Required]
    [MinLength(1)]
    public List<SaleItemRequest> Items { get; init; } = [];
    /// <summary>Amount of cash provided by the customer.</summary>
    public decimal CashTendered { get; init; }
    /// <summary>Payment method used ("Cash" or "Card").</summary>
    [Required]
    public string PaymentMethod { get; init; } = "Cash";
    /// <summary>Customer from the store's Clientes list; null means "Consumidor Final".</summary>
    public Guid? CustomerId { get; init; }
}

/// <summary>Response returned after a sale is successfully created.</summary>
public record CreateSaleResponse
{
    /// <summary>Unique identifier for the created sale.</summary>
    public Guid Id { get; init; }
    /// <summary>Client-generated unique identifier for idempotency.</summary>
    public Guid ExternalId { get; init; }
    /// <summary>Human-readable receipt number.</summary>
    public string ReceiptNumber { get; init; } = string.Empty;
    /// <summary>Items included in the sale.</summary>
    public List<SaleItemResponse> Items { get; init; } = [];
    /// <summary>Subtotal before taxes.</summary>
    public decimal SubTotal { get; init; }
    /// <summary>Total tax amount.</summary>
    public decimal TaxTotal { get; init; }
    /// <summary>Grand total including taxes.</summary>
    public decimal Total { get; init; }
    /// <summary>Amount of cash provided by the customer.</summary>
    public decimal CashTendered { get; init; }
    /// <summary>Change returned to the customer.</summary>
    public decimal ChangeGiven { get; init; }
    /// <summary>Name of the cashier who processed the sale.</summary>
    public string CashierName { get; init; } = string.Empty;
    /// <summary>Date and time the sale was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Payment method used ("Cash" or "Card").</summary>
    public string PaymentMethod { get; init; } = "Cash";
    /// <summary>Identifier of the store where the sale occurred.</summary>
    public Guid? StoreId { get; init; }
}

/// <summary>Aggregated sales statistics for reporting.</summary>
public record SalesStatsResponse
{
    /// <summary>Total revenue generated in the period.</summary>
    public decimal TotalRevenue { get; init; }
    /// <summary>Total number of transactions in the period.</summary>
    public int TransactionCount { get; init; }
    /// <summary>Average sale value in the period.</summary>
    public decimal AverageSale { get; init; }
    /// <summary>Percentage change in revenue compared to the previous period.</summary>
    public decimal? RevenueChangePercent { get; init; }
    /// <summary>Percentage change in transaction count compared to the previous period.</summary>
    public decimal? TransactionChangePercent { get; init; }
    /// <summary>Percentage change in average sale value compared to the previous period.</summary>
    public decimal? AvgSaleChangePercent { get; init; }
    /// <summary>Number of products with stock below minimum levels.</summary>
    public int LowStockCount { get; init; }
    /// <summary>Revenue and transaction breakdown per payment method.</summary>
    public List<PaymentMethodStatsItem> ByPaymentMethod { get; init; } = [];
}

/// <summary>Aggregated sales figures for a single payment method.</summary>
public record PaymentMethodStatsItem
{
    /// <summary>Payment method ("Cash" or "Card").</summary>
    public string PaymentMethod { get; init; } = string.Empty;
    /// <summary>Total revenue for this payment method.</summary>
    public decimal Revenue { get; init; }
    /// <summary>Number of transactions for this payment method.</summary>
    public int TransactionCount { get; init; }
}
