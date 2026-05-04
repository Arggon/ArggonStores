using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class StorefrontProductService
{
    private readonly PosDbContext _context;
    private readonly IStoreProductPriceResolver _priceResolver;

    public StorefrontProductService(PosDbContext context, IStoreProductPriceResolver priceResolver)
    {
        _context = context;
        _priceResolver = priceResolver;
    }

    public async Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(
        string? search,
        int page,
        int pageSize,
        Guid? categoryId,
        Guid? storeId = null)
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
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var productIds = products.Select(p => p.Id).ToList();
        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId);

        var availableStocks = await _context.StoreInventories
            .AsNoTracking()
            .Where(si => productIds.Contains(si.ProductId))
            .GroupBy(si => si.ProductId)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(si => si.Stock));

        return new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.Select(p =>
            {
                availableStocks.TryGetValue(p.Id, out var stock);
                return new StorefrontProductDto
                {
                    Id = p.Id,
                    Barcode = p.Barcode,
                    Name = p.Name,
                    Description = p.Description,
                    Price = resolvedPrices.GetValueOrDefault(p.Id, p.Price),
                    BasePrice = p.Price,
                    TaxRate = p.TaxRate,
                    UnitType = p.UnitType.ToString(),
                    CategoryName = p.Category?.Name,
                    AvailableStock = stock,
                    InStock = stock > 0
                };
            }).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Id == id && p.IsActive)
            .SingleOrDefaultAsync();

        if (product is null)
            return null;

        var availableStock = storeId.HasValue
            ? await _context.StoreInventories
                .AsNoTracking()
                .Where(si => si.ProductId == id && si.StoreId == storeId.Value)
                .Select(si => (decimal?)si.Stock)
                .FirstOrDefaultAsync() ?? 0m
            : await _context.StoreInventories
                .AsNoTracking()
                .Where(si => si.ProductId == id)
                .Select(si => (decimal?)si.Stock)
                .SumAsync() ?? 0m;

        var resolvedPrice = await _priceResolver.GetPriceAsync(product.Id, storeId);

        return new StorefrontProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
            BasePrice = product.Price,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType.ToString(),
            CategoryName = product.Category?.Name,
            AvailableStock = availableStock,
            InStock = availableStock > 0
        };
    }
}
