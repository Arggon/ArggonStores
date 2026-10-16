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
    /// <summary>Paid online orders in this store placed with the customer's email.</summary>
    public int OrderCount { get; set; }
    /// <summary>Completed POS counter sales linked to this customer.</summary>
    public int CounterSaleCount { get; set; }
    /// <summary>Paid online orders + completed counter sales.</summary>
    public decimal TotalSpent { get; set; }
    /// <summary>Most recent purchase (online order or counter sale).</summary>
    public DateTime? LastOrderAt { get; set; }
}

/// <summary>One purchase in a customer's history (counter sale or online order).</summary>
public sealed class StoreCustomerHistoryItem
{
    public DateTime CreatedAt { get; set; }
    /// <summary>"Mostrador" (POS sale) or "Online" (ecommerce order).</summary>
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

/// <summary>Minimal customer data for the POS picker (cashier-visible).</summary>
public sealed class StoreCustomerLookupDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? DocumentNumber { get; set; }
    public string? Phone { get; set; }
}
