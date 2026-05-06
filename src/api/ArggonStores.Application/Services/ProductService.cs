using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class ProductService
{
    private readonly PosDbContext _context;
    private readonly IStoreProductPriceResolver _priceResolver;

    public ProductService(PosDbContext context, IStoreProductPriceResolver priceResolver)
    {
        _context = context;
        _priceResolver = priceResolver;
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

        var products = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var productIds = products.Select(p => p.Id).ToList();
        var resolvedPrices = await _priceResolver.GetPricesAsync(productIds, storeId);

        var items = products.Select(p => new ProductDto
        {
            Id = p.Id,
            Barcode = p.Barcode,
            Name = p.Name,
            Description = p.Description,
            Price = resolvedPrices.GetValueOrDefault(p.Id, p.Price),
            BasePrice = p.Price,
            UnitType = p.UnitType.ToString(),
            TaxRate = p.TaxRate,
            CategoryId = p.CategoryId,
            IsActive = p.IsActive,
            Category = p.Category == null ? null : new CategoryDto
            {
                Name = p.Category.Name,
                ParentName = p.Category.ParentCategory != null ? p.Category.ParentCategory.Name : null
            }
        }).ToList();

        return new PaginatedResponse<ProductDto>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductDto?> GetByBarcodeAsync(string barcode, Guid? storeId = null)
    {
        var product = await _context.Products
            .Include(p => p.Category)
                .ThenInclude(c => c!.ParentCategory)
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Barcode == barcode);

        if (product is null)
            return null;

        var resolvedPrice = await _priceResolver.GetPriceAsync(product.Id, storeId);

        return new ProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Price = resolvedPrice,
            BasePrice = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
            IsActive = product.IsActive,
            Category = product.Category == null ? null : new CategoryDto
            {
                Name = product.Category.Name,
                ParentName = product.Category.ParentCategory?.Name
            }
        };
    }

    public async Task<ProductDetailDto?> GetByIdAsync(Guid id, Guid? storeId = null)
    {
        var product = await _context.Products
            .Include(p => p.Category)
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id);

        if (product is null)
            return null;

        var resolvedPrice = await _priceResolver.GetPriceAsync(product.Id, storeId);

        return new ProductDetailDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = resolvedPrice,
            BasePrice = product.Price,
            UnitType = product.UnitType.ToString(),
            TaxRate = product.TaxRate,
            CategoryId = product.CategoryId,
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

    public async Task<ProductDetailDto> CreateAsync(CreateProductRequest request, Guid? storeId = null)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        var categoryExists = await _context.Categories.AnyAsync(c => c.Id == request.CategoryId);
        if (!categoryExists)
            throw new InvalidOperationException("Category not found.");

        var now = DateTime.UtcNow;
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
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Products.Add(product);

        if (storeId.HasValue)
        {
            _context.StoreProducts.Add(new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                IsActive = true,
                AddedAt = now
            });

            _context.StoreInventories.Add(new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                Stock = 0,
                MinStock = 0,
                UpdatedAt = now
            });

            _context.StoreProductPrices.Add(new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = storeId.Value,
                ProductId = product.Id,
                Price = request.Price,
                UpdatedAt = now
            });
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("A product with this barcode already exists.");
        }

        return (await GetByIdAsync(product.Id, storeId))!;
    }

    public async Task<ProductDetailDto?> UpdateAsync(Guid id, UpdateProductRequest request, Guid? changedByUserId = null, Guid? storeId = null)
    {
        var product = await _context.Products.FindAsync(id);
        if (product is null)
            return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Product name is required.");

        if (request.Price <= 0)
            throw new InvalidOperationException("Price must be greater than zero.");

        var categoryExists = await _context.Categories.AnyAsync(c => c.Id == request.CategoryId);
        if (!categoryExists)
            throw new InvalidOperationException("Category not found.");

        var oldPrice = product.Price;
        product.Barcode = request.Barcode;
        product.Name = request.Name;
        product.Description = request.Description;
        product.Price = request.Price;
        product.UnitType = request.UnitType;
        product.TaxRate = request.TaxRate;
        product.CategoryId = request.CategoryId;
        product.UpdatedAt = DateTime.UtcNow;

        if (oldPrice != request.Price)
        {
            _context.ProductPriceHistories.Add(new ProductPriceHistory
            {
                Id = Guid.NewGuid(),
                ProductId = id,
                StoreId = null,
                Price = request.Price,
                ChangedAt = DateTime.UtcNow,
                ChangedByUserId = changedByUserId
            });
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("A product with this barcode already exists.");
        }

        return await GetByIdAsync(id, storeId);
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

    public async Task<List<PriceHistoryDto>> GetPriceHistoryAsync(Guid productId, Guid storeId)
    {
        var history = await _context.ProductPriceHistories
            .AsNoTracking()
            .Where(h => h.ProductId == productId && h.StoreId == storeId)
            .OrderByDescending(h => h.ChangedAt)
            .Select(h => new PriceHistoryDto
            {
                Id = h.Id,
                ProductId = h.ProductId,
                StoreId = h.StoreId,
                Price = h.Price,
                ChangedAt = h.ChangedAt,
                ChangedByUserName = h.ChangedByUserId.HasValue
                    ? _context.Users.Where(u => u.Id == h.ChangedByUserId.Value).Select(u => u.FullName).FirstOrDefault()
                    : null
            })
            .ToListAsync();

        return history;
    }
}
