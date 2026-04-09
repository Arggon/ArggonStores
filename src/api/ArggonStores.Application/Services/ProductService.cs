using ArggonStores.Application.DTOs;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class ProductService
{
    private readonly PosDbContext _context;

    public ProductService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<PaginatedResponse<ProductDto>> GetProductsAsync(
        string? search,
        int page = 1,
        int pageSize = 20)
    {
        var query = _context.Products
            .Include(p => p.Category)
                .ThenInclude(c => c!.ParentCategory)
            .AsNoTracking()
            .Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(lower));
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ProductDto
            {
                Id = p.Id,
                Barcode = p.Barcode,
                Name = p.Name,
                Price = p.Price,
                UnitType = p.UnitType.ToString(),
                TaxRate = p.TaxRate,
                CategoryId = p.CategoryId,
                Stock = p.Stock,
                IsActive = p.IsActive,
                Category = p.Category == null ? null : new CategoryDto
                {
                    Name = p.Category.Name,
                    ParentName = p.Category.ParentCategory != null ? p.Category.ParentCategory.Name : null
                }
            })
            .ToListAsync();

        return new PaginatedResponse<ProductDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductDto?> GetByBarcodeAsync(string barcode)
    {
        var product = await _context.Products
            .Include(p => p.Category)
                .ThenInclude(c => c!.ParentCategory)
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Barcode == barcode);

        if (product is null)
            return null;

        return new ProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Price = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            Stock = product.Stock,
            IsActive = product.IsActive,
            Category = product.Category == null ? null : new CategoryDto
            {
                Name = product.Category.Name,
                ParentName = product.Category.ParentCategory?.Name
            }
        };
    }
}
