namespace ArggonStores.Shared.Export;

/// <summary>Merchant store operational data dump (Terms / DPA A.8). Secrets never included.</summary>
public sealed class MerchantDataExportDocument
{
    public DateTime ExportedAtUtc { get; init; }
    public Guid StoreId { get; init; }
    public string FormatVersion { get; init; } = "4";

    /// <summary>Per-section row counts and truncation flags (JSON + CSV # sections).</summary>
    public List<MerchantDataExportSectionInfo> Sections { get; init; } = [];

    public MerchantStoreExportRow Store { get; init; } = new();
    public MerchantStoreConfigExportRow Config { get; init; } = new();
    public List<MerchantCatalogExportRow> Catalog { get; init; } = [];
    public List<MerchantCustomerExportRow> Customers { get; init; } = [];
    public List<MerchantOrderExportRow> Orders { get; init; } = [];
    public List<MerchantOrderItemExportRow> OrderItems { get; init; } = [];
    public List<MerchantSaleExportRow> Sales { get; init; } = [];
    public List<MerchantSaleItemExportRow> SaleItems { get; init; } = [];
    public List<MerchantPaymentTransactionExportRow> PaymentTransactions { get; init; } = [];
    public List<MerchantStockMovementExportRow> StockMovements { get; init; } = [];
    public List<MerchantCashShiftExportRow> CashShifts { get; init; } = [];
    public List<MerchantStaffExportRow> Staff { get; init; } = [];
    public MerchantSubscriptionExportRow? Subscription { get; init; }
}

public sealed class MerchantDataExportSectionInfo
{
    public string Name { get; init; } = string.Empty;
    public int RowCount { get; init; }
    public bool Truncated { get; init; }
}

public sealed class MerchantStoreExportRow
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? Hours { get; init; }
    public string Subdomain { get; init; } = string.Empty;
    public string? Cuit { get; init; }
    public string? LegalName { get; init; }
    public string? IvaCondition { get; init; }
    public string? GrossIncomeNumber { get; init; }
    public DateOnly? ActivityStartDate { get; init; }
    public string? ReceptorConditionKey { get; init; }
    public int? ReceptorCondicionIvaId { get; init; }
    public int? ReceptorDocTipo { get; init; }
    public string? ReceptorDocNro { get; init; }
    public string? ReceptorName { get; init; }
    public int ReceptorProfileVersion { get; init; }
    public DateTime? ReceptorUpdatedAt { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public sealed class MerchantStoreConfigExportRow
{
    public bool RequireIndependentApprover { get; init; }
    public bool DeliveryEnabled { get; init; }
    public string? Timezone { get; init; }
    public bool? MercadoPagoEnabled { get; init; }
    public bool MercadoPagoConfigured { get; init; }
    public string? MercadoPagoMode { get; init; }
    public string? MercadoPagoSellerEmail { get; init; }
    public DateTime? MercadoPagoAuthorizedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public sealed class MerchantCatalogExportRow
{
    public Guid ProductId { get; init; }
    public string Barcode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public decimal TaxRate { get; init; }
    public Guid? CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public bool ProductIsActive { get; init; }
    public bool LinkedIsActive { get; init; }
    public decimal? Price { get; init; }
    public decimal? Stock { get; init; }
    public int? MinStock { get; init; }
}

public sealed class MerchantCustomerExportRow
{
    public Guid Id { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? DocumentNumber { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Notes { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
}

public sealed class MerchantOrderExportRow
{
    public Guid Id { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string CustomerEmail { get; init; } = string.Empty;
    public string? CustomerPhone { get; init; }
    public string FulfillmentMethod { get; init; } = string.Empty;
    public string PaymentMethod { get; init; } = string.Empty;
    public string? ShippingAddressLine1 { get; init; }
    public string? ShippingAddressLine2 { get; init; }
    public string? City { get; init; }
    public string? StateOrProvince { get; init; }
    public string? PostalCode { get; init; }
    public string? Notes { get; init; }
    public decimal SubTotal { get; init; }
    public decimal TaxTotal { get; init; }
    public decimal Total { get; init; }
    public string Status { get; init; } = string.Empty;
    public string PaymentStatus { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? PaidAt { get; init; }
}

public sealed class MerchantOrderItemExportRow
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Barcode { get; init; } = string.Empty;
    public decimal UnitPrice { get; init; }
    public decimal Quantity { get; init; }
    public decimal TaxRate { get; init; }
    public decimal LineSubTotal { get; init; }
    public decimal LineTaxTotal { get; init; }
    public decimal LineTotal { get; init; }
}

public sealed class MerchantSaleExportRow
{
    public Guid Id { get; init; }
    public string ReceiptNumber { get; init; } = string.Empty;
    public string? CashierName { get; init; }
    public decimal SubTotal { get; init; }
    public decimal TaxTotal { get; init; }
    public decimal Total { get; init; }
    public string Status { get; init; } = string.Empty;
    public string PaymentMethod { get; init; } = string.Empty;
    public string? Source { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerDocument { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class MerchantSaleItemExportRow
{
    public Guid Id { get; init; }
    public Guid SaleId { get; init; }
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Barcode { get; init; } = string.Empty;
    public decimal UnitPrice { get; init; }
    public decimal Quantity { get; init; }
    public decimal TaxRate { get; init; }
    public decimal LineTotal { get; init; }
    public decimal? Weight { get; init; }
}

/// <summary>
/// Business fields only. Never includes raw payloads, init-point URLs, tokens, or card PAN.
/// Card brand / last4 are omitted when the store has no such columns on PaymentTransaction.
/// </summary>
public sealed class MerchantPaymentTransactionExportRow
{
    public Guid Id { get; init; }
    public Guid? OrderId { get; init; }
    public Guid? SaleId { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public decimal Amount { get; init; }
    public string Currency { get; init; } = "ARS";
    public string Method { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string? ProviderOperationId { get; init; }
    public decimal? RefundedAmount { get; init; }
    public string? ProviderStatus { get; init; }
}

public sealed class MerchantStockMovementExportRow
{
    public Guid Id { get; init; }
    public Guid ProductId { get; init; }
    public decimal Quantity { get; init; }
    public string Type { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public Guid? UserId { get; init; }
    public string? Notes { get; init; }
    public Guid? EcommerceOrderId { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class MerchantCashShiftExportRow
{
    public Guid Id { get; init; }
    public Guid CashierId { get; init; }
    public DateTime OpenedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public decimal OpeningBalance { get; init; }
    public decimal? ClosingBalance { get; init; }
    public decimal ExpectedBalance { get; init; }
    public decimal? Difference { get; init; }
    public string Status { get; init; } = string.Empty;
    public string ReconciliationStatus { get; init; } = string.Empty;
    public Guid? ApprovedByUserId { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public Guid? AdjustedByUserId { get; init; }
    public DateTime? AdjustedAt { get; init; }
    public string? AdjustmentNote { get; init; }
    public string? Notes { get; init; }
    public List<MerchantCashTransactionExportRow> Transactions { get; init; } = [];
}

public sealed class MerchantCashTransactionExportRow
{
    public Guid Id { get; init; }
    public Guid CashShiftId { get; init; }
    public string Type { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string? ReferenceType { get; init; }
    public Guid? ReferenceId { get; init; }
    public string? Notes { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class MerchantStaffExportRow
{
    public Guid Id { get; init; }
    public string Username { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class MerchantSubscriptionExportRow
{
    public string Status { get; init; } = string.Empty;
    public string? AccessMode { get; init; }
    public string? CancelReason { get; init; }
    public DateTime TrialStartedAt { get; init; }
    public DateTime TrialEndsAt { get; init; }
    public DateTime? SuspendedSince { get; init; }
    public DateTime? CancelledAt { get; init; }
    public DateTime? ReadOnlySince { get; init; }
}
