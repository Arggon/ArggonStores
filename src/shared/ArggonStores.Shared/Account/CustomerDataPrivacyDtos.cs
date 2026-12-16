namespace ArggonStores.Shared.Account;

public sealed class CustomerDataExportDto
{
    public string SchemaVersion { get; set; } = "arggonstores.customer-data-export.v3";
    public DateTime GeneratedAt { get; set; }
    public CustomerDataExportAccountDto Account { get; set; } = new();
    public List<CustomerDataExportAddressDto> Addresses { get; set; } = [];
    public List<CustomerDataExportOrderDto> Orders { get; set; } = [];
    public List<CustomerDataExportCartDto> Carts { get; set; } = [];
    public List<CustomerDataExportWithdrawalRequestDto> WithdrawalRequests { get; set; } = [];
    public List<CustomerDataExportSessionDto> Sessions { get; set; } = [];
    public List<CustomerDataExportConsentDto> DataTransferConsents { get; set; } = [];
}

public sealed class CustomerDataExportConsentDto
{
    public string SubjectKind { get; set; } = string.Empty;
    public Guid? OrderId { get; set; }
    public DateTime ConsentedAt { get; set; }
    public string TextVersion { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
}

public sealed class CustomerDataExportAccountDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class CustomerDataExportAddressDto
{
    public string Label { get; set; } = string.Empty;
    public string Line1 { get; set; } = string.Empty;
    public string? Line2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string StateOrProvince { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class CustomerDataExportOrderDto
{
    public Guid OrderId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string FulfillmentMethod { get; set; } = string.Empty;
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? ShippingAddressLine1 { get; set; }
    public string? ShippingAddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
    public List<CustomerDataExportOrderItemDto> Items { get; set; } = [];
    public List<CustomerDataExportPaymentDto> Payments { get; set; } = [];
}

public sealed class CustomerDataExportOrderItemDto
{
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class CustomerDataExportPaymentDto
{
    public string Provider { get; set; } = string.Empty;
    public string? ProviderPaymentId { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal? RefundedAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public sealed class CustomerDataExportCartDto
{
    public Guid StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<CustomerDataExportCartItemDto> Items { get; set; } = [];
}

public sealed class CustomerDataExportCartItemDto
{
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class CustomerDataExportWithdrawalRequestDto
{
    public Guid OrderId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public string BuyerEmail { get; set; } = string.Empty;
    public string ClaimCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime MerchantResponseDeadlineAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public decimal? RefundedAmount { get; set; }
}

public sealed class CustomerDataExportSessionDto
{
    public string? DeviceFingerprint { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public sealed class CustomerDeleteAccountRequest
{
    public string Password { get; set; } = string.Empty;
    public string Confirmation { get; set; } = string.Empty;
}

public sealed class GuestOrderDataRequest
{
    public Guid OrderId { get; set; }
    public string Email { get; set; } = string.Empty;
}

public sealed class GuestOrderDataExportDto
{
    public string SchemaVersion { get; set; } = "arggonstores.guest-order-data-export.v1";
    public DateTime GeneratedAt { get; set; }
    public GuestOrderDataExportBuyerDto Buyer { get; set; } = new();
    public List<CustomerDataExportOrderDto> Orders { get; set; } = [];
    public List<CustomerDataExportWithdrawalRequestDto> WithdrawalRequests { get; set; } = [];
    public List<CustomerDataExportConsentDto> DataTransferConsents { get; set; } = [];
}

public sealed class GuestOrderDataExportBuyerDto
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
}
