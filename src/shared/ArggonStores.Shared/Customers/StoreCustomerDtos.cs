namespace ArggonStores.Shared.Customers;

public sealed class StoreCustomerDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? DocumentNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }

    public int OrderCount { get; set; }

    public int CounterSaleCount { get; set; }

    public decimal TotalSpent { get; set; }

    public DateTime? LastOrderAt { get; set; }
}


public sealed class StoreCustomerHistoryItem
{
    public DateTime CreatedAt { get; set; }

    public string Channel { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public string Status { get; set; } = string.Empty;
}

public sealed class SaveStoreCustomerRequest
{
    public string FullName { get; set; } = string.Empty;
    public string? DocumentNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Notes { get; set; }
}


public sealed class StoreCustomerLookupDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? DocumentNumber { get; set; }
    public string? Phone { get; set; }
}
