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
            .Where(p => p.IsActive && _context.StoreInventories.Any(si => si.ProductId == p.Id && si.Stock > 0));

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
            .Select(p => new
            {
                Product = p,
                Name = p.Name,
                AvailableStock = _context.StoreInventories
                    .Where(si => si.ProductId == p.Id)
                    .Select(si => (decimal?)si.Stock)
                    .Sum() ?? 0m
            })
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.Select(p => MapStorefrontProduct(p.Product, p.AvailableStock)).ToList(),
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
            .Where(p => p.Id == id && p.IsActive)
            .Select(p => new
            {
                Product = p,
                AvailableStock = _context.StoreInventories
                    .Where(si => si.ProductId == p.Id)
                    .Select(si => (decimal?)si.Stock)
                    .Sum() ?? 0m
            })
            .SingleOrDefaultAsync();

        return product is null ? null : MapStorefrontProduct(product.Product, product.AvailableStock);
    }

    private static StorefrontProductDto MapStorefrontProduct(Product product, decimal availableStock)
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
            AvailableStock = availableStock,
            InStock = availableStock > 0
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
