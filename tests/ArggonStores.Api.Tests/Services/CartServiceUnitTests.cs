using ArggonStores.Application.Cart;
using ArggonStores.Domain;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArggonStores.Tests.Services;

public class CartServiceUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid OtherStoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private static readonly Guid OtherProductId = Guid.NewGuid();

    private static CartService CreateService(
        out Mock<ICartRepository> cartRepository,
        out Mock<IStoreInventoryRepository> inventoryRepository,
        out Mock<IProductRepository> productRepository,
        out Mock<IStoreProductPriceRepository> priceRepository,
        out Mock<IUnitOfWork> unitOfWork)
    {
        cartRepository = new Mock<ICartRepository>();
        inventoryRepository = new Mock<IStoreInventoryRepository>();
        productRepository = new Mock<IProductRepository>();
        priceRepository = new Mock<IStoreProductPriceRepository>();
        unitOfWork = new Mock<IUnitOfWork>();

        return new CartService(
            cartRepository.Object,
            inventoryRepository.Object,
            productRepository.Object,
            priceRepository.Object,
            unitOfWork.Object);
    }

    private static Product BuildProduct(Guid id, decimal taxRate = 0.21m, string name = "Milk")
    {
        return new Product(id, $"barcode-{id:N}", name, null, UnitType.Unit, taxRate, Guid.NewGuid(), DateTime.UtcNow);
    }

    private static StoreInventory BuildInventory(Guid productId, decimal stock)
    {
        return new StoreInventory(Guid.NewGuid(), StoreId, productId, stock, 0, DateTime.UtcNow);
    }

    private static void SetupAvailability(
        Mock<IStoreInventoryRepository> inventoryRepository,
        Mock<IProductRepository> productRepository,
        Mock<IStoreProductPriceRepository> priceRepository,
        List<StoreInventory> inventory,
        List<Product> products,
        List<StoreProductPrice> prices)
    {
        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(inventory);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(products);
        priceRepository
            .Setup(r => r.GetPricesForProductsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(prices);
    }

    // ── UpsertCartAsync: totals & item math ──────────────────────────

    [Fact]
    public async Task UpsertCart_NewCart_ComputesTotalsAndReturnsCreated()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out var unitOfWork);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "jane@example.com",
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 2 }
            ]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.Created);
        Assert.True(result.Found);
        Assert.NotNull(result.Cart);
        Assert.Equal(20m, result.Cart.SubTotal);
        Assert.Equal(4.20m, result.Cart.TaxTotal);
        Assert.Equal(24.20m, result.Cart.Total);
        Assert.Equal("jane@example.com", result.Cart.CustomerEmail);

        var item = Assert.Single(result.Cart.Items);
        Assert.Equal(ProductId, item.ProductId);
        Assert.Equal("Milk", item.ProductName);
        Assert.Equal(10m, item.UnitPrice);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(20m, item.LineSubTotal);
        Assert.Equal(4.20m, item.LineTaxTotal);
        Assert.Equal(24.20m, item.LineTotal);

        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Once);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpsertCart_MultipleProducts_AggregatesTotals()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var milk = BuildProduct(ProductId);
        var bread = BuildProduct(OtherProductId, name: "Bread");
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 50m), BuildInventory(OtherProductId, 30m)],
            [milk, bread],
            [
                new StoreProductPrice { ProductId = ProductId, Price = 10m },
                new StoreProductPrice { ProductId = OtherProductId, Price = 3.50m }
            ]);

        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 2 },
                new CartLineRequest { ProductId = OtherProductId, Quantity = 4 }
            ]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.Created);
        Assert.NotNull(result.Cart);
        Assert.Equal(2, result.Cart.Items.Count);
        // Milk: 2 * 10 = 20 + 21% = 24.20 ; Bread: 4 * 3.50 = 14 + 21% = 16.94
        Assert.Equal(34m, result.Cart.SubTotal);
        Assert.Equal(7.14m, result.Cart.TaxTotal);
        Assert.Equal(41.14m, result.Cart.Total);
    }

    [Fact]
    public async Task UpsertCart_DuplicateProductLines_KeepsOneLineItemPerRequestLine()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 2 },
                new CartLineRequest { ProductId = ProductId, Quantity = 1 }
            ]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.NotNull(result.Cart);
        Assert.Equal(2, result.Cart.Items.Count);
        Assert.All(result.Cart.Items, i => Assert.Equal(ProductId, i.ProductId));
        Assert.Equal(30m, result.Cart.SubTotal);
    }

    [Fact]
    public async Task UpsertCart_MergesInventoryRowsForSameProduct_WhenCheckingStock()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 5m), BuildInventory(ProductId, 3m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 8 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.Found);
        Assert.NotNull(result.Cart);
        Assert.Equal(80m, result.Cart.SubTotal);
    }

    // ── UpsertCartAsync: validation failures ─────────────────────────

    [Fact]
    public async Task UpsertCart_EmptyItems_Throws()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = new CreateOrUpdateCartRequest { Items = [] };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("At least one item is required.", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task UpsertCart_NonPositiveQuantity_Throws(decimal quantity)
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = quantity }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("Quantity must be greater than zero.", ex.Message);
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_Throws()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 5m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 6 }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("Insufficient stock for Milk.", ex.Message);
    }

    [Fact]
    public async Task UpsertCart_ProductWithoutPrice_Throws()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            []);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("Product Milk has no price configured for this store.", ex.Message);
    }

    [Fact]
    public async Task UpsertCart_ProductNotAvailableInStore_Throws()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(OtherProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("One or more products are unavailable.", ex.Message);
    }

    // ── UpsertCartAsync: update path & multi-tenant scoping ──────────

    [Fact]
    public async Task UpsertCart_UpdatePath_CartNotFound_ReturnsNotFound()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out _);

        cartRepo
            .Setup(r => r.GetWithItemsTrackingAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceCart?)null);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = Guid.NewGuid(),
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.Found);
        Assert.False(result.Created);
        Assert.Null(result.Cart);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpsertCart_UpdatePath_CartFromAnotherStore_ReturnsNotFound()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out _);

        var cartId = Guid.NewGuid();
        var foreignCart = new EcommerceCart(cartId, OtherStoreId, DateTime.UtcNow);
        cartRepo
            .Setup(r => r.GetWithItemsTrackingAsync(cartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(foreignCart);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.Found);
        Assert.False(result.Created);
        Assert.Null(result.Cart);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpsertCart_UpdatePath_RecomputesTotalsAndStoresItems()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out var unitOfWork);

        var cartId = Guid.NewGuid();
        var existingCart = new EcommerceCart(cartId, StoreId, DateTime.UtcNow.AddDays(-1));
        cartRepo
            .Setup(r => r.GetWithItemsTrackingAsync(cartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCart);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            CustomerEmail = "update@example.com",
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 3 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.Created);
        Assert.True(result.Found);
        Assert.NotNull(result.Cart);
        Assert.Equal(cartId, result.Cart.Id);
        Assert.Equal(30m, result.Cart.SubTotal);
        Assert.Equal(6.30m, result.Cart.TaxTotal);
        Assert.Equal(36.30m, result.Cart.Total);
        Assert.Equal("update@example.com", result.Cart.CustomerEmail);

        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Once);
        cartRepo.Verify(r => r.AddItemsAsync(It.Is<IEnumerable<EcommerceCartItem>>(items => items.Count() == 1), It.IsAny<CancellationToken>()), Times.Once);
        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Never);
        cartRepo.Verify(r => r.Update(It.IsAny<EcommerceCart>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpsertCart_UpdatePath_InsufficientStock_KeepsPreviousItems()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out var unitOfWork);

        var cartId = Guid.NewGuid();
        var existingCart = new EcommerceCart(cartId, StoreId, DateTime.UtcNow.AddDays(-1));
        existingCart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Milk", $"barcode-{ProductId:N}", 10m, 1m, 0.21m, 10m, 2.10m, 12.10m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsTrackingAsync(cartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCart);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 5m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 6 }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));
        Assert.Equal("Insufficient stock for Milk.", ex.Message);

        cartRepo.Verify(r => r.AddItemsAsync(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
        cartRepo.Verify(r => r.Update(It.IsAny<EcommerceCart>()), Times.Never);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpsertCart_ConcurrencyConflict_ThrowsDomainValidationException()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out var unitOfWork);

        var cartId = Guid.NewGuid();
        var existingCart = new EcommerceCart(cartId, StoreId, DateTime.UtcNow.AddDays(-1));
        cartRepo
            .Setup(r => r.GetWithItemsTrackingAsync(cartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCart);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("Concurrency conflict"));

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.UpsertCartAsync(request, StoreId));

        Assert.Equal("The cart was modified by another operation. Please try again.", ex.Message);
    }

    // ── GetCartByIdAsync & DeleteCartAsync ───────────────────────────

    [Fact]
    public async Task GetCartById_CartFromAnotherStore_ReturnsNull()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), OtherStoreId, DateTime.UtcNow);
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetCartById_StoreMatches_ReturnsMappedDto()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow, "jane@example.com", 20m, 4.20m, 24.20m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        Assert.NotNull(result);
        Assert.Equal(cart.Id, result.Id);
        Assert.Equal(20m, result.SubTotal);
        Assert.Equal("jane@example.com", result.CustomerEmail);
        var item = Assert.Single(result.Items);
        Assert.Equal("Milk", item.ProductName);
    }

    [Fact]
    public async Task DeleteCart_CartFromAnotherStore_ReturnsFalseAndDoesNotRemove()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out var unitOfWork);

        var cart = new EcommerceCart(Guid.NewGuid(), OtherStoreId, DateTime.UtcNow);
        cartRepo
            .Setup(r => r.GetByIdAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        var result = await service.DeleteCartAsync(cart.Id, StoreId);

        Assert.False(result);
        cartRepo.Verify(r => r.Remove(It.IsAny<EcommerceCart>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteCart_StoreMatches_RemovesAndSaves()
    {
        var service = CreateService(out var cartRepo, out _, out _, out _, out var unitOfWork);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow);
        cartRepo
            .Setup(r => r.GetByIdAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        var result = await service.DeleteCartAsync(cart.Id, StoreId);

        Assert.True(result);
        cartRepo.Verify(r => r.Remove(cart), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
