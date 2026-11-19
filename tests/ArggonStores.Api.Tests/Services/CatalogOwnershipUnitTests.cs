using ArggonStores.Application.Categories;
using ArggonStores.Application.Common;
using ArggonStores.Application.Products;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Issue #729: only the store that owns a catalog product or category may edit or
/// delete it. An existing row owned by another store, by the Platform or with an
/// unknown owner type throws <see cref="CatalogOwnershipException"/> (403); a missing
/// id still returns null/false (404).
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
        Product product, params Guid[] linkedStores) => CreateProductService(product, linkedStores, inactiveLinks: []);

    private static (ProductService Service, Mock<IProductRepository> Products, Mock<IUnitOfWork> UnitOfWork) CreateProductService(
        Product product, Guid[] linkedStores, Guid[] inactiveLinks)
    {
        var products = new Mock<IProductRepository>();
        products.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(product);

        var links = new Mock<IStoreProductRepository>();
        links.Setup(r => r.ExistsAsync(It.IsAny<Guid>(), product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid storeId, Guid _, CancellationToken _) => linkedStores.Contains(storeId) || inactiveLinks.Contains(storeId));
        links.Setup(r => r.ExistsActiveAsync(It.IsAny<Guid>(), product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid storeId, Guid _, CancellationToken _) => linkedStores.Contains(storeId));

        var unitOfWork = new Mock<IUnitOfWork>();
        var service = new ProductService(
            products.Object,
            new Mock<IProductImageRepository>().Object,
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
    public async Task UpdateProduct_LinkedButOwnedByAnotherStore_ThrowsOwnershipAndLeavesProductUntouched()
    {
        var product = NewProduct(owner: StoreB);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA, StoreB);

        await Assert.ThrowsAsync<CatalogOwnershipException>(
            () => service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA));

        Assert.Equal("Yerba", product.Name);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProduct_PlatformProduct_ThrowsOwnership()
    {
        var product = NewProduct(owner: null);
        Assert.Equal(OwnerType.Platform, product.OwnerType);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA);

        await Assert.ThrowsAsync<CatalogOwnershipException>(
            () => service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA));
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProduct_UnknownOwnerType_IsDeniedByDefault()
    {
        var product = NewProduct(owner: StoreA);
        typeof(Product).GetProperty(nameof(Product.OwnerType))!.SetValue(product, (OwnerType)3);
        var (service, _, _) = CreateProductService(product, StoreA);

        await Assert.ThrowsAsync<CatalogOwnershipException>(
            () => service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA));
    }

    [Fact]
    public async Task UpdateProduct_MissingId_ReturnsNull()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product, StoreA);

        Assert.Null(await service.UpdateAsync(Guid.NewGuid(), Hijack(product), Guid.NewGuid(), StoreA));
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_ExistingWithoutStoreId_ThrowsOwnership()
    {
        // Existing product + no caller store is a 403, not a 404.
        var product = NewProduct(owner: StoreA);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA);

        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), storeId: null));
        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.SoftDeleteAsync(product.Id, storeId: null));
        Assert.True(product.IsActive);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_MissingIdWithoutStoreId_ReturnsNotFound()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product, StoreA);
        var missing = Guid.NewGuid();

        Assert.Null(await service.UpdateAsync(missing, Hijack(product), Guid.NewGuid(), storeId: null));
        Assert.False(await service.SoftDeleteAsync(missing, storeId: null));
    }

    [Fact]
    public async Task SoftDeleteProduct_LinkedButOwnedByAnotherStore_ThrowsOwnershipAndStaysActive()
    {
        var product = NewProduct(owner: StoreB);
        var (service, _, unitOfWork) = CreateProductService(product, StoreA, StoreB);

        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.SoftDeleteAsync(product.Id, StoreA));
        Assert.True(product.IsActive);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SoftDeleteProduct_OwnedButNoLongerLinked_ThrowsOwnership()
    {
        var product = NewProduct(owner: StoreA);
        var (service, _, _) = CreateProductService(product);

        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.SoftDeleteAsync(product.Id, StoreA));
        Assert.True(product.IsActive);
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_OwnerWithOnlyInactiveLink_ThrowsOwnership()
    {
        // Inactive StoreProducts links are not linkers (same rule as the backfill).
        var product = NewProduct(owner: StoreA);
        var (service, _, unitOfWork) = CreateProductService(product, linkedStores: [], inactiveLinks: [StoreA]);

        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.UpdateAsync(product.Id, Hijack(product), Guid.NewGuid(), StoreA));
        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.SoftDeleteAsync(product.Id, StoreA));
        Assert.True(product.IsActive);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateProduct_WithoutStore_IsRejectedAndNothingIsAdded()
    {
        var products = new Mock<IProductRepository>();
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(r => r.ExistsAsync(CategoryId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var service = new ProductService(
            products.Object,
            new Mock<IProductImageRepository>().Object,
            new Mock<IStoreProductRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStoreProductPriceRepository>().Object,
            categories.Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IStockVersionService>().Object);

        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new CreateProductRequest
        {
            Barcode = "7790000000003",
            Name = "Mate",
            Price = 10m,
            UnitType = "Unit",
            TaxRate = 0.21m,
            CategoryId = CategoryId
        }, storeId: null));

        products.Verify(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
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
            new Mock<IProductImageRepository>().Object,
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
        Assert.Equal(OwnerType.Store, added!.OwnerType);
        Assert.Equal(StoreA, added.OwnerStoreId);
    }

    private static Category NewCategory(Guid? owner) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Bebidas",
        OwnerType = owner is null ? OwnerType.Platform : OwnerType.Store,
        OwnerStoreId = owner
    };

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
    public async Task UpdateCategory_NotOwnedByCaller_ThrowsOwnershipAndLeavesCategoryUntouched(bool platform)
    {
        var category = NewCategory(platform ? null : StoreB);
        var (service, _, unitOfWork) = CreateCategoryService(category);

        await Assert.ThrowsAsync<CatalogOwnershipException>(
            () => service.UpdateAsync(category.Id, new UpdateCategoryRequest { Name = "Hijacked" }, StoreA));

        Assert.Equal("Bebidas", category.Name);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateCategory_UnknownOwnerType_IsDeniedByDefault()
    {
        var category = NewCategory(StoreA);
        category.OwnerType = (OwnerType)3;
        var (service, _, _) = CreateCategoryService(category);

        await Assert.ThrowsAsync<CatalogOwnershipException>(
            () => service.UpdateAsync(category.Id, new UpdateCategoryRequest { Name = "Hijacked" }, StoreA));
    }

    [Fact]
    public async Task UpdateCategory_MissingId_ReturnsNull()
    {
        var (service, _, _) = CreateCategoryService(NewCategory(StoreA));

        Assert.Null(await service.UpdateAsync(Guid.NewGuid(), new UpdateCategoryRequest { Name = "X" }, StoreA));
    }

    [Fact]
    public async Task UpdateCategory_OwnedByCaller_Renames()
    {
        var category = NewCategory(StoreA);
        var (service, _, _) = CreateCategoryService(category);

        var result = await service.UpdateAsync(category.Id, new UpdateCategoryRequest { Name = "Gaseosas" }, StoreA);

        Assert.NotNull(result);
        Assert.Equal("Gaseosas", category.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteCategory_NotOwnedByCaller_ThrowsOwnershipAndDoesNotRemove(bool platform)
    {
        var category = NewCategory(platform ? null : StoreB);
        var (service, repository, _) = CreateCategoryService(category);

        await Assert.ThrowsAsync<CatalogOwnershipException>(() => service.DeleteAsync(category.Id, StoreA));
        repository.Verify(r => r.Remove(It.IsAny<Category>()), Times.Never);
    }

    [Fact]
    public async Task DeleteCategory_OwnedByCaller_Removes()
    {
        var category = NewCategory(StoreA);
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
        Assert.Equal(OwnerType.Store, added!.OwnerType);
        Assert.Equal(StoreA, added.OwnerStoreId);
    }

    [Fact]
    public void PlatformOwnedProduct_IsNotOwnedByAnyStore()
    {
        var product = new Product(Guid.NewGuid(), "111", "Platform Item", null, UnitType.Unit, 0.21m, Guid.NewGuid(), DateTime.UtcNow);
        Assert.Equal(OwnerType.Platform, product.OwnerType);
        Assert.False(product.IsOwnedBy(Guid.NewGuid()));
    }
}
