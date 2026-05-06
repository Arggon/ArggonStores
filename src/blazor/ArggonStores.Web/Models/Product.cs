namespace ArggonStores.Web.Models;

public class CategoryDto
{
    public string Name { get; set; } = string.Empty;
    public string? ParentName { get; set; }
}

public class ProductDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string? Description { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? Price { get; set; }
    public decimal? BasePrice { get; set; }
    public string UnitType { get; set; } = "Unit";
    public decimal TaxRate { get; set; }
    public decimal Stock { get; set; }
    public int MinStock { get; set; }
    public string CategoryId { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public CategoryDto? Category { get; set; }
}

public class PaginatedResponse<T>
{
    public List<T> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
}
