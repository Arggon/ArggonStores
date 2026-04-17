using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StorefrontProductService
{
    private readonly PosDbContext _context;

    public StorefrontProductService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(
        string? search,
        int page,
        int pageSize,
        Guid? categoryId)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.Stock > 0);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(lower) || p.Barcode.ToLower().Contains(lower));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        var totalCount = await query.CountAsync();
        var products = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.Select(MapStorefrontProduct).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<StorefrontProductDto?> GetProductByIdAsync(Guid id)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .SingleOrDefaultAsync(p => p.Id == id && p.IsActive);

        return product is null ? null : MapStorefrontProduct(product);
    }

    private static StorefrontProductDto MapStorefrontProduct(Product product)
    {
        return new StorefrontProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType.ToString(),
            CategoryName = product.Category?.Name,
            AvailableStock = product.Stock,
            InStock = product.Stock > 0
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
