namespace ArggonStores.Web.Models;

public class SaleItem
{
    public string Id { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal? Weight { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineTotal { get; set; }
}

public class Sale
{
    public string Id { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string ReceiptNumber { get; set; } = string.Empty;
    public string CashierName { get; set; } = string.Empty;
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public decimal CashTendered { get; set; }
    public decimal ChangeGiven { get; set; }
    public string Status { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public List<SaleItem> Items { get; set; } = new();
    public string? Source { get; set; }
    public string? PaymentMethod { get; set; }
}

public class CreateSaleItemRequest
{
    public string ProductId { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
}

public class CreateSaleRequest
{
    public string ExternalId { get; set; } = string.Empty;
    public decimal CashTendered { get; set; }
    public string? PaymentMethod { get; set; }
    public List<CreateSaleItemRequest> Items { get; set; } = new();
}

public class CreateSaleResponse
{
    public string Id { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string ReceiptNumber { get; set; } = string.Empty;
    public List<SaleItem> Items { get; set; } = new();
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public decimal CashTendered { get; set; }
    public decimal ChangeGiven { get; set; }
    public string CashierName { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string? PaymentMethod { get; set; }
}

public class CardPaymentRequest
{
    public string Token { get; set; } = string.Empty;
    public string PaymentMethodId { get; set; } = string.Empty;
    public int Installments { get; set; }
    public string? IssuerId { get; set; }
    public string? PayerEmail { get; set; }
    public decimal Amount { get; set; }
    public string ExternalId { get; set; } = string.Empty;
    public List<CreateSaleItemRequest> Items { get; set; } = new();
}

public class CardPaymentResponse
{
    public bool Success { get; set; }
    public CreateSaleResponse? Sale { get; set; }
    public long? PaymentId { get; set; }
    public string? StatusDetail { get; set; }
    public string? ErrorMessage { get; set; }
}

public class SalesStats
{
    public decimal TotalRevenue { get; set; }
    public int TransactionCount { get; set; }
    public decimal AverageSale { get; set; }
    public decimal? RevenueChangePercent { get; set; }
    public decimal? TransactionChangePercent { get; set; }
    public decimal? AvgSaleChangePercent { get; set; }
    public int LowStockCount { get; set; }
}
