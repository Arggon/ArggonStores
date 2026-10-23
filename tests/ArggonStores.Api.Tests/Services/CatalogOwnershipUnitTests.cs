using ArggonStores.Application.Categories;
using ArggonStores.Application.Common;
using ArggonStores.Application.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Issue #729: only the store that owns a catalog product or category may edit or
/// delete it. Every other caller gets the same "not found" answer (null/false,
/// mapped to 404 by the controllers) as a row that does not exist.
/// </summary>
public class CatalogOwnershipUnitTests
{
    private static readonly Guid StoreA = Guid.NewGuid();
    private static readonly Guid StoreB = Guid.NewGuid();
    private static readonly Guid CategoryId = Guid.NewGuid();

    private static Product NewProduct(Guid? owner)
    {
        var product = new Product(Guid.NewGuid(), "7790000000001", "Yerba", null, UnitType.Unit, 0.21m, CategoryId, DateTime.UtcNow);
        if (owner is { } o)
            product.AssignOwner(o);
        return product;
    }

    private static (ProductService Service, Mock<IProductRepository> Products, Mock<IUnitOfWork> UnitOfWork) CreateProductService(
        Product product, params Guid[] linkedStores)
    {
        var products = new Mock<IProductRepository>();
        products.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(product);

        var links = new Mock<IStoreProductRepository>();
        links.Setup(r => r.ExistsAsync(It.IsAny<Guid>(), product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid storeId, Guid _, CancellationToken _) => linkedStores.Contains(storeId));

        var unitOfWork = new Mock<IUnitOfWork>();
        var service = new ProductService(
            products.Object,
            links.Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStoreProductPriceRepository>().Object,
            new Mock<ICategoryRepository>().Object,
            unitOfWork.Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IStockVersionService>().Object);
        return (service, products, unitOfWork);
    }

    private static UpdateProductRequest Hijack(Product product) => new()
    {
        Barcode = product.Barcode,
        Name = "Hijacked",
        Price = 1m,
        UnitType = "Unit",
        TaxRate = 0.21m,
        CategoryId = CategoryId
    };

    [Fact]
    public async Task UpdateProduct_LinkedButOwnedByAnotherStore_ReturnsNullAndLeavesProductUntouched()
    {
        var product = NewProduct(owner: StoreB);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA, StoreB);

        var result = await service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA);

        Assert.Null(result);
        Assert.Equal("Yerba", product.Name);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProduct_LegacyUnownedProduct_ReturnsNull()
    {
        var product = NewProduct(owner: null);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA);

        var result = await service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA);

        Assert.Null(result);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProduct_WithoutStoreId_ReturnsNull()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product, StoreA);

        Assert.Null(await service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), storeId: null));
    }

    [Fact]
    public async Task SoftDeleteProduct_LinkedButOwnedByAnotherStore_ReturnsFalseAndStaysActive()
    {
        var product = NewProduct(owner: StoreB);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA, StoreB);

        Assert.False(await service.SoftDeleteAsync(product.Id, StoreA));
        Assert.True(product.IsActive);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SoftDeleteProduct_OwnedButNoLongerLinked_ReturnsFalse()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product);

        Assert.False(await service.SoftDeleteAsync(product.Id, StoreA));
        Assert.True(product.IsActive);
    }

    [Fact]
    public async Task SoftDeleteProduct_OwnedAndLinked_Deactivates()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product, StoreA);

        Assert.True(await service.SoftDeleteAsync(product.Id, StoreA));
        Assert.False(product.IsActive);
    }

    [Fact]
    public async Task CreateProduct_AssignsCallerStoreAsOwner()
    {
        var products = new Mock<IProductRepository>();
        Product? added = null;
        products.Setup(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()))
            .Callback((Product p, CancellationToken _) => added = p);
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(r => r.ExistsAsync(CategoryId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var service = new ProductService(
            products.Object,
            new Mock<IStoreProductRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStoreProductPriceRepository>().Object,
            categories.Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IStockVersionService>().Object);

        // The read-back after save is not mocked; ownership is decided before it.
        await Record.ExceptionAsync(() => service.CreateAsync(new CreateProductRequest
        {
            Barcode = "7790000000002",
            Name = "Mate",
            Price = 10m,
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = CategoryId
        }, StoreA));

        Assert.NotNull(added);
        Assert.Equal(StoreA, added!.OwnerStoreId);
    }

    private static (CategoryService Service, Mock<ICategoryRepository> Repository, Mock<IUnitOfWork> UnitOfWork) CreateCategoryService(Category category)
    {
        var repository = new Mock<ICategoryRepository>();
        repository.Setup(r => r.GetByIdAsync(category.Id, It.IsAny<CancellationToken>())).ReturnsAsync(category);
        repository.Setup(r => r.GetWithChildrenAsync(It.IsAny<CancellationToken>())).ReturnsAsync([category]);
        repository.Setup(r => r.GetAllWithParentNameAsync(It.IsAny<CancellationToken>())).ReturnsAsync([category]);
        var unitOfWork = new Mock<IUnitOfWork>();
        return (new CategoryService(repository.Object, unitOfWork.Object, new Mock<IDbExceptionInspector>().Object), repository, unitOfWork);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateCategory_NotOwnedByCaller_ReturnsNullAndLeavesCategoryUntouched(bool legacyUnowned)
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Bebidas", OwnerStoreId = legacyUnowned ? null : StoreB };
        var (service, _, unitOfWork) = CreateCategoryService(category);

        var result = await service.UpdateAsync(category.Id, new UpdateCategoryRequest { Name = "Hijacked" }, StoreA);

        Assert.Null(result);
        Assert.Equal("Bebidas", category.Name);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCategory_OwnedByCaller_Renames()
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Bebidas", OwnerStoreId = StoreA };
        var (service, _, _) = CreateCategoryService(category);

        var result = await service.UpdateAsync(category.Id, new UpdateCategoryRequest { Name = "Gaseosas" }, StoreA);

        Assert.NotNull(result);
        Assert.Equal("Gaseosas", category.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteCategory_NotOwnedByCaller_ReturnsFalseAndDoesNotRemove(bool legacyUnowned)
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Bebidas", OwnerStoreId = legacyUnowned ? null : StoreB };
        var (service, repository, _) = CreateCategoryService(category);

        Assert.False(await service.DeleteAsync(category.Id, StoreA));
        repository.Verify(r => r.Remove(It.IsAny<Category>()), Times.Never);
    }

    [Fact]
    public async Task DeleteCategory_OwnedByCaller_Removes()
    {
        var category = new Category { Id = Guid.NewGuid(), Name = "Bebidas", OwnerStoreId = StoreA };
        var (service, repository, _) = CreateCategoryService(category);

        Assert.True(await service.DeleteAsync(category.Id, StoreA));
        repository.Verify(r => r.Remove(category), Times.Once);
    }

    [Fact]
    public async Task CreateCategory_AssignsCallerStoreAsOwner()
    {
        var repository = new Mock<ICategoryRepository>();
        Category? added = null;
        repository.Setup(r => r.AddAsync(It.IsAny<Category>(), It.IsAny<CancellationToken>()))
            .Callback((Category c, CancellationToken _) => added = c);
        repository.Setup(r => r.GetAllWithParentNameAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => added is null ? [] : [added]);
        var service = new CategoryService(repository.Object, new Mock<IUnitOfWork>().Object, new Mock<IDbExceptionInspector>().Object);

        await service.CreateAsync(new CreateCategoryRequest { Name = "Almacén" }, StoreA);

        Assert.NotNull(added);
        Assert.Equal(StoreA, added!.OwnerStoreId);
    }
}
