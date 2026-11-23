namespace ArggonStores.Domain.Abstractions;


public record MarketplacePaginatedResult
{
    public List<MarketplaceSearchQueryItem> Items { get; init; } = [];
    public int TotalCount { get; init; }
}


public record MarketplaceSearchQueryItem
{
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public string UnitType { get; init; } = string.Empty;
    public List<MarketplaceStoreQueryItem> Stores { get; init; } = [];
}


public record MarketplaceStoreQueryItem
{
    public Guid ProductId { get; init; }
    public Guid StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string Subdomain { get; init; } = string.Empty;
    public decimal Stock { get; init; }
    public decimal Price { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}
