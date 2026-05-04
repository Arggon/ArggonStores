namespace ArggonStores.Application.DTOs;

public class SearchRequest
{
    public string? Query { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
}

public class SearchResult
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public decimal Price { get; set; }
    public string UnitType { get; set; } = string.Empty;
    public List<StoreProductResult> Stores { get; set; } = [];
}

public class StoreProductResult
{
    public Guid StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public string Subdomain { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public decimal Price { get; set; }
    public double? Distance { get; set; }
}
