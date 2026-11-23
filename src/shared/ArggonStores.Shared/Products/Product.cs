namespace ArggonStores.Shared.Products;


public record CategoryDto
{

    public string Name { get; init; } = string.Empty;

    public string? ParentName { get; init; }
}


public record ProductDto
{

    public Guid Id { get; init; }

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public decimal Price { get; init; }

    public string UnitType { get; init; } = string.Empty;

    public decimal TaxRate { get; init; }

    public Guid CategoryId { get; init; }

    public bool IsActive { get; init; }

    public bool Perishable { get; init; }

    public CategoryDto? Category { get; init; }

    public decimal Stock { get; init; }

    public int MinStock { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }




    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}


public record ProductDetailDto
{

    public Guid Id { get; init; }

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public decimal Price { get; init; }

    public string UnitType { get; init; } = string.Empty;

    public decimal TaxRate { get; init; }

    public Guid CategoryId { get; init; }

    public bool IsActive { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }

    public string? CategoryName { get; init; }

    public CategoryDto? Category { get; init; }




    public IReadOnlyList<ProductImageDto> Images { get; init; } = [];
}


public record ProductCatalogDto
{

    public Guid Id { get; init; }

    public string Barcode { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string UnitType { get; init; } = string.Empty;

    public CategoryDto? Category { get; init; }
}


public record PaginatedResponse<T>
{

    public IReadOnlyList<T> Items { get; init; } = [];

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
}
