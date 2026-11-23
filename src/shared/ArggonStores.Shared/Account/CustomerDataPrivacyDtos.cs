namespace ArggonStores.Shared.Account;







public sealed class CustomerDataExportDto
{
    public string SchemaVersion { get; set; } = "arggonstores.customer-data-export.v1";
    public DateTime GeneratedAt { get; set; }
    public CustomerDataExportAccountDto Account { get; set; } = new();
    public List<CustomerDataExportAddressDto> Addresses { get; set; } = [];
    public List<CustomerDataExportOrderDto> Orders { get; set; } = [];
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
}

public sealed class CustomerDataExportOrderItemDto
{
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}






public sealed class CustomerDeleteAccountRequest
{
    public string Password { get; set; } = string.Empty;
    public string Confirmation { get; set; } = string.Empty;
}
