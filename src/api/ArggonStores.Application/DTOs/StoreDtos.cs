namespace ArggonStores.Application.DTOs;

public class CreateStoreDto
{
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Subdomain { get; set; } = string.Empty;
    public string? OwnerUsername { get; set; }
    public string? OwnerPassword { get; set; }
}

public class RegisterStoreResponseDto
{
    public Guid StoreId { get; set; }
    public Guid UserId { get; set; }
}

public class UpdateStoreDto
{
    public string? Name { get; set; }
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Subdomain { get; set; }
}

public class StoreDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Subdomain { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class StoreSummaryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public string? Address { get; set; }
    public string Subdomain { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class PublicStoreDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Hours { get; set; }
    public string? LogoUrl { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Subdomain { get; set; } = string.Empty;
}

public class SelectProductsRequest
{
    public List<Guid> ProductIds { get; set; } = new();
}