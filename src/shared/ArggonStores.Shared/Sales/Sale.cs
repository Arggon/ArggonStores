using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Shared.Sales;


public record SaleItemResponse
{

    public Guid ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public string Barcode { get; init; } = string.Empty;

    public decimal UnitPrice { get; init; }

    public decimal Quantity { get; init; }

    public decimal? Weight { get; init; }

    public decimal TaxRate { get; init; }

    public decimal LineTotal { get; init; }
}


public record SaleResponse
{

    public Guid Id { get; init; }

    public Guid ExternalId { get; init; }

    public string ReceiptNumber { get; init; } = string.Empty;

    public List<SaleItemResponse> Items { get; init; } = [];

    public decimal SubTotal { get; init; }

    public decimal TaxTotal { get; init; }

    public decimal Total { get; init; }

    public decimal CashTendered { get; init; }

    public decimal ChangeGiven { get; init; }

    public string CashierName { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public string? Source { get; init; }

    public string PaymentMethod { get; init; } = "Cash";

    public Guid? StoreId { get; init; }

    public Guid? CustomerId { get; init; }

    public string? CustomerName { get; init; }

    public string? CustomerDocument { get; init; }
}


public record SaleItemRequest
{

    public Guid ProductId { get; init; }

    public decimal Quantity { get; init; }

    public decimal? Weight { get; init; }
}


public record CreateSaleRequest
{

    public Guid ExternalId { get; init; }

    [Required]
    [MinLength(1)]
    public List<SaleItemRequest> Items { get; init; } = [];

    public decimal CashTendered { get; init; }

    [Required]
    public string PaymentMethod { get; init; } = "Cash";

    public Guid? CustomerId { get; init; }
}


public record CreateSaleResponse
{

    public Guid Id { get; init; }

    public Guid ExternalId { get; init; }

    public string ReceiptNumber { get; init; } = string.Empty;

    public List<SaleItemResponse> Items { get; init; } = [];

    public decimal SubTotal { get; init; }

    public decimal TaxTotal { get; init; }

    public decimal Total { get; init; }

    public decimal CashTendered { get; init; }

    public decimal ChangeGiven { get; init; }

    public string CashierName { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; }

    public string PaymentMethod { get; init; } = "Cash";

    public Guid? StoreId { get; init; }
}


public record SalesStatsResponse
{

    public decimal TotalRevenue { get; init; }

    public int TransactionCount { get; init; }

    public decimal AverageSale { get; init; }

    public decimal? RevenueChangePercent { get; init; }

    public decimal? TransactionChangePercent { get; init; }

    public decimal? AvgSaleChangePercent { get; init; }

    public int LowStockCount { get; init; }

    public List<PaymentMethodStatsItem> ByPaymentMethod { get; init; } = [];
}


public record PaymentMethodStatsItem
{

    public string PaymentMethod { get; init; } = string.Empty;

    public decimal Revenue { get; init; }

    public int TransactionCount { get; init; }
}
