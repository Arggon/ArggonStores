using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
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
        int pageSize = 20,
        Guid? categoryId = null,
        bool includeInactive = false,
        Guid? storeId = null)
    {
        IQueryable<Product> query = _context.Products
            .Include(p => p.Category)
                .ThenInclude(c => c!.ParentCategory)
            .Where(p => storeId == null || p.StoreProducts.Any(sp => sp.StoreId == storeId && sp.IsActive))
            .AsNoTracking();

        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(lower) || (p.Barcode != null && p.Barcode.ToLower().Contains(lower)));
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

    public async Task<ProductDetailDto?> GetByIdAsync(Guid id)
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id);

        if (product is null)
            return null;

        return new ProductDetailDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            Stock = product.Stock,
            IsActive = product.IsActive,
            CreatedAt = product.CreatedAt,
            UpdatedAt = product.UpdatedAt,
            CategoryName = product.Category?.Name,
            Category = product.Category == null ? null : new CategoryDto
            {
                Name = product.Category.Name,
                ParentName = null
            }
        };
    }

    public async Task<ProductDetailDto> CreateAsync(CreateProductRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        if (request.Stock < 0)
            throw new InvalidOperationException("Stock cannot be negative.");

        var categoryExists = await _context.Categories.AnyAsync(c => c.Id == request.CategoryId);
        if (!categoryExists)
            throw new InvalidOperationException("Category not found.");

        var product = new Product
        {
            Id = Guid.NewGuid(),
            Barcode = request.Barcode,
            Name = request.Name,
            Description = request.Description,
            Price = request.Price,
            UnitType = request.UnitType,
            TaxRate = request.TaxRate,
            CategoryId = request.CategoryId,
            Stock = (decimal)request.Stock,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.Products.Add(product);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("A product with this barcode already exists.");
        }

        return (await GetByIdAsync(product.Id))!;
    }

    public async Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request)
    {
        var product = await _context.Products.FindAsync(id);
        if (product is null)
            return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        if (request.Stock < 0)
            throw new InvalidOperationException("Stock cannot be negative.");

        var categoryExists = await _context.Categories.AnyAsync(c => c.Id == request.CategoryId);
        if (!categoryExists)
            throw new InvalidOperationException("Category not found.");

        product.Barcode = request.Barcode;
        product.Name = request.Name;
        product.Description = request.Description;
        product.Price = request.Price;
        product.UnitType = request.UnitType;
        product.TaxRate = request.TaxRate;
        product.CategoryId = request.CategoryId;
        product.Stock = (decimal)request.Stock;
        product.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("A product with this barcode already exists.");
        }

        return await GetByIdAsync(id);
    }

    public async Task<bool> SoftDeleteAsync(Guid id)
    {
        var product = await _context.Products.FindAsync(id);
        if (product is null)
            return false;

        product.IsActive = false;
        product.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<List<ProductCatalogDto>> GetCatalogAsync()
    {
        var products = await _context.Products
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new ProductCatalogDto
            {
                Id = p.Id,
                Barcode = p.Barcode,
                Name = p.Name,
                Price = p.Price,
                UnitType = p.UnitType.ToString()
            })
            .ToListAsync();

        return products;
    }
}
