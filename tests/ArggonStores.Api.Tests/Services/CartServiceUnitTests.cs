using ArggonStores.Application.Cart;
using ArggonStores.Domain;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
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
        out Mock<IUnitOfWork> unitOfWork,
        ArggonStores.Application.Common.ITaxPolicy? taxPolicy = null)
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
            unitOfWork.Object,
            new NoopCartUpsertBarrier(), taxPolicy ?? EnabledTaxPolicyStub.Instance,
            NullLogger<CartService>.Instance);
    }

    private static void SetupTransaction(Mock<IUnitOfWork> unitOfWork)
    {
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(
                It.IsAny<Func<CancellationToken, Task<bool>>>(),
                It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken ct) => operation(ct));
    }

    private static Product BuildProduct(Guid id, decimal taxRate = 0.21m, string name = "Milk", global::ArggonStores.Domain.Enums.UnitType unitType = global::ArggonStores.Domain.Enums.UnitType.Unit)
    {
        return new Product(id, $"barcode-{id:N}", name, null, unitType, taxRate, Guid.NewGuid(), DateTime.UtcNow);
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

        Assert.False(result.IsError);
        var upsert = result.Value;
        Assert.True(upsert.Created);
        Assert.True(upsert.Found);
        Assert.NotNull(upsert.Cart);
        Assert.Equal(20m, upsert.Cart.SubTotal);
        Assert.Equal(4.20m, upsert.Cart.TaxTotal);
        Assert.Equal(24.20m, upsert.Cart.Total);
        Assert.Equal("jane@example.com", upsert.Cart.CustomerEmail);

        var item = Assert.Single(upsert.Cart.Items);
        Assert.Equal(ProductId, item.ProductId);
        Assert.Equal("Milk", item.ProductName);
        Assert.Equal(10m, item.UnitPrice);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(20m, item.LineSubTotal);
        Assert.Equal(4.20m, item.LineTaxTotal);
        Assert.Equal(24.20m, item.LineTotal);

        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Once);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>()), Times.Never);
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

        Assert.False(result.IsError);
        var upsert = result.Value;
        Assert.True(upsert.Created);
        Assert.NotNull(upsert.Cart);
        Assert.Equal(2, upsert.Cart.Items.Count);
        // Milk: 2 * 10 = 20 + 21% = 24.20 ; Bread: 4 * 3.50 = 14 + 21% = 16.94
        Assert.Equal(34m, upsert.Cart.SubTotal);
        Assert.Equal(7.14m, upsert.Cart.TaxTotal);
        Assert.Equal(41.14m, upsert.Cart.Total);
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

        Assert.False(result.IsError);
        Assert.NotNull(result.Value.Cart);
        Assert.Equal(2, result.Value.Cart.Items.Count);
        Assert.All(result.Value.Cart.Items, i => Assert.Equal(ProductId, i.ProductId));
        Assert.Equal(30m, result.Value.Cart.SubTotal);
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

        Assert.False(result.IsError);
        Assert.True(result.Value.Found);
        Assert.NotNull(result.Value.Cart);
        Assert.Equal(80m, result.Value.Cart.SubTotal);
    }

    // ── UpsertCartAsync: validation failures ─────────────────────────

    [Fact]
    public async Task UpsertCart_EmptyItems_ReturnsValidationError()
    {
        var service = CreateService(out _, out _, out _, out _, out _);

        var request = new CreateOrUpdateCartRequest { Items = [] };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("At least one item is required.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpsertCart_AtLineCap_IsAccepted()
    {
        // issue #47: exactly MaxLinesPerUpsert distinct purchasable lines is allowed.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out var unitOfWork);

        var productIds = Enumerable.Range(0, CartService.MaxLinesPerUpsert)
            .Select(_ => Guid.NewGuid())
            .ToList();

        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            productIds.Select(id => BuildInventory(id, 100m)).ToList(),
            productIds.Select(id => BuildProduct(id)).ToList(),
            productIds.Select(id => new StoreProductPrice { ProductId = id, Price = 10m }).ToList());

        var request = new CreateOrUpdateCartRequest
        {
            Items = productIds.Select(id => new CartLineRequest { ProductId = id, Quantity = 1m }).ToList()
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        Assert.Equal(CartService.MaxLinesPerUpsert, result.Value.Cart!.Items.Count);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpsertCart_OverLineCap_ReturnsCodedValidationErrorBeforeLookups()
    {
        // issue #47: cap+1 lines is rejected with the structured code; the rejection
        // happens before any repository access (availability lookups must not run).
        var service = CreateService(out _, out var inventoryRepo, out _, out _, out _);

        var request = new CreateOrUpdateCartRequest
        {
            Items = Enumerable.Range(0, CartService.MaxLinesPerUpsert + 1)
                .Select(_ => new CartLineRequest { ProductId = Guid.NewGuid(), Quantity = 1m })
                .ToList()
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        var error = result.FirstError;
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(CartErrorCodes.TooManyLines, error.Code);
        Assert.Equal(CartService.MaxLinesPerUpsert, Assert.IsType<int>(error.Metadata![CartSyncErrorMetadata.MaxLines]));

        inventoryRepo.Verify(
            r => r.GetByStoreProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task UpsertCart_NonPositiveQuantity_ReturnsValidationError(decimal quantity)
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

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Quantity must be greater than zero.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_ReturnsValidationError()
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

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Insufficient stock for Milk.", result.FirstError.Description);
        Assert.Equal(CartErrorCodes.InsufficientStock, result.FirstError.Code);
        Assert.Equal(ProductId, Assert.IsType<Guid>(result.FirstError.Metadata![CartSyncErrorMetadata.ProductId]));
        // task-issue-32: availableQuantity is the adjust-to value min(available, requested);
        // the rejection fires only when available < requested, so here min(5, 6) = 5.
        Assert.Equal(5m, Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.AvailableQuantity]));
        Assert.Equal(6m, Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.RequestedQuantity]));
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_ReportsAdjustToQuantityAsMinOfAvailableAndRequested()
    {
        // task-issue-32: the metadata reports the ADJUST-TO value min(available, requested),
        // not a raw live-stock readout — the anonymous endpoint must not publish exact stock
        // beyond what the caller's own request implies. With stock 3 and requested 5 the
        // rejection reports 3 (min(3, 5)), never a figure above the requested quantity.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 3m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 5 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(CartErrorCodes.InsufficientStock, result.FirstError.Code);
        var availableQuantity = Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.AvailableQuantity]);
        var requestedQuantity = Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.RequestedQuantity]);
        Assert.Equal(Math.Min(3m, 5m), availableQuantity);
        Assert.Equal(5m, requestedQuantity);
        Assert.True(availableQuantity <= requestedQuantity);
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_WeightProduct_ReportsAdjustToQuantity()
    {
        // task-issue-32: the min applies to weight products the same way — requested
        // 2.5 kg against 1.3 kg in stock adjusts to 1.3.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId, unitType: global::ArggonStores.Domain.Enums.UnitType.Weight, name: "Bananas");
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 1.3m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 2.5m }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(CartErrorCodes.InsufficientStock, result.FirstError.Code);
        Assert.Equal(1.3m, Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.AvailableQuantity]));
        Assert.Equal(2.5m, Assert.IsType<decimal>(result.FirstError.Metadata![CartSyncErrorMetadata.RequestedQuantity]));
    }

    [Fact]
    public async Task UpsertCart_StockSuffices_IsAccepted()
    {
        // task-issue-32: when available stock covers the request (10 ≥ 2) no rejection —
        // and therefore no availableQuantity disclosure — exists at all.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 10m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 2 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var item = Assert.Single(result.Value.Cart!.Items);
        Assert.Equal(2m, item.Quantity);
    }

    [Fact]
    public async Task UpsertCart_QuantityExactlyAtStock_IsAccepted()
    {
        // task-issue-32 boundary: the rejection condition is strict (available < requested),
        // so a request exactly equal to stock is accepted, not rejected.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 5m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 5 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var item = Assert.Single(result.Value.Cart!.Items);
        Assert.Equal(5m, item.Quantity);
    }

    [Fact]
    public async Task UpsertCart_QuantityAtCap_IsAccepted()
    {
        // issue #46: the cap must not block a (large but) legitimate cart line.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, CartService.MaxQuantityPerLine)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = CartService.MaxQuantityPerLine }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var item = Assert.Single(result.Value.Cart!.Items);
        Assert.Equal(CartService.MaxQuantityPerLine, item.Quantity);
    }

    [Fact]
    public async Task UpsertCart_QuantityOverCap_ReturnsCodedValidationErrorBeforeStockCheck()
    {
        // issue #46: stock alone no longer bounds Quantity — an over-cap line is
        // rejected with a structured code even when stock would also be insufficient,
        // so the reported reason is the cap, not availability.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 5m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = CartService.MaxQuantityPerLine + 1 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        var error = result.FirstError;
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(CartErrorCodes.QuantityTooLarge, error.Code);
        Assert.Equal(ProductId, Assert.IsType<Guid>(error.Metadata![CartSyncErrorMetadata.ProductId]));
        Assert.Equal(CartService.MaxQuantityPerLine + 1m, Assert.IsType<decimal>(error.Metadata[CartSyncErrorMetadata.RequestedQuantity]));
        Assert.Equal(CartService.MaxQuantityPerLine, Assert.IsType<decimal>(error.Metadata[CartSyncErrorMetadata.MaxQuantity]));
    }

    [Fact]
    public async Task UpsertCart_ProductWithoutPrice_ReturnsValidationError()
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

        var result = await service.UpsertCartAsync(request, StoreId);

        // bug-issue-58: an unpriced product is unpurchasable (the storefront never
        // lists it). A cart consisting solely of unpurchasable lines is still rejected.
        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("One or more products are unavailable.", result.FirstError.Description);
    }

    [Fact]
    public async Task UpsertCart_MixedPurchasableAndUnpurchasableLines_DropsUnpurchasableOnly()
    {
        // bug-issue-58: a stale line for a product that is no longer purchasable in
        // the store must not block persistence of the rest of the guest cart.
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var purchasable = BuildProduct(ProductId, taxRate: 0.08m);
        var stale = BuildProduct(OtherProductId, taxRate: 0.08m);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [purchasable, stale],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 2 },
                new CartLineRequest { ProductId = OtherProductId, Quantity = 1 }
            ]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var cart = result.Value.Cart;
        Assert.NotNull(cart);
        var line = Assert.Single(cart.Items);
        Assert.Equal(ProductId, line.ProductId);
        Assert.Equal(2m, line.Quantity);
    }

    [Fact]
    public async Task UpsertCart_ProductNotAvailableInStore_ReturnsValidationError()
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

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("One or more products are unavailable.", result.FirstError.Description);
    }

    // ── UpsertCartAsync: quantity scale validation ───────────────────

    [Fact]
    public async Task UpsertCart_UnitProductFractionalQuantity_ReturnsValidationError()
    {
        var service = CreateService(out _, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId, unitType: ArggonStores.Domain.Enums.UnitType.Unit);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1.5m }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Invalid quantity for Milk: whole units only.", result.FirstError.Description);
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(1.735)]
    [InlineData(1.555)]
    public async Task UpsertCart_WeightProductBeyondTwoDecimals_ReturnsValidationError(decimal quantity)
    {
        var service = CreateService(out _, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId, unitType: ArggonStores.Domain.Enums.UnitType.Weight, name: "Tomatoes");
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = quantity }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal($"Invalid quantity for Tomatoes: at most {CartItem.MaxWeightDecimalPlaces} decimal places for weight products.", result.FirstError.Description);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(1.7)]
    [InlineData(1.9)]
    [InlineData(1.1)]
    [InlineData(0.05)]
    [InlineData(0.12)]
    [InlineData(1.75)]
    public async Task UpsertCart_WeightProductWithinTwoDecimals_Succeeds(decimal quantity)
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId, unitType: ArggonStores.Domain.Enums.UnitType.Weight, name: "Tomatoes");
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = quantity }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var item = Assert.Single(result.Value.Cart!.Items);
        Assert.Equal(quantity, item.Quantity);
        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpsertCart_UnitProductWholeQuantity_Succeeds()
    {
        var service = CreateService(out var cartRepo, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var product = BuildProduct(ProductId);
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m)],
            [product],
            [new StoreProductPrice { ProductId = ProductId, Price = 10m }]);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 3 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var item = Assert.Single(result.Value.Cart!.Items);
        Assert.Equal(3m, item.Quantity);
        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Once);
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

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal("Cart not found.", result.FirstError.Description);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>()), Times.Never);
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

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal("Cart not found.", result.FirstError.Description);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>()), Times.Never);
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

        SetupTransaction(unitOfWork);
        cartRepo
            .Setup(r => r.TryUpdateWithVersionAsync(It.IsAny<Guid>(), It.IsAny<uint>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            CustomerEmail = "update@example.com",
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 3 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        var upsert = result.Value;
        Assert.False(upsert.Created);
        Assert.True(upsert.Found);
        Assert.NotNull(upsert.Cart);
        Assert.Equal(cartId, upsert.Cart.Id);
        Assert.Equal(30m, upsert.Cart.SubTotal);
        Assert.Equal(6.30m, upsert.Cart.TaxTotal);
        Assert.Equal(36.30m, upsert.Cart.Total);
        Assert.Equal("update@example.com", upsert.Cart.CustomerEmail);

        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>()), Times.Once);
        cartRepo.Verify(r => r.AddItemsAsync(It.Is<IEnumerable<EcommerceCartItem>>(items => items.Count() == 1), It.IsAny<CancellationToken>()), Times.Once);
        cartRepo.Verify(r => r.AddAsync(It.IsAny<EcommerceCart>(), It.IsAny<CancellationToken>()), Times.Never);
        cartRepo.Verify(r => r.Update(It.IsAny<EcommerceCart>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpsertCart_UpdatePath_InsufficientStock_ReturnsValidationErrorAndKeepsPreviousItems()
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

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Insufficient stock for Milk.", result.FirstError.Description);

        cartRepo.Verify(r => r.AddItemsAsync(It.IsAny<IEnumerable<EcommerceCartItem>>(), It.IsAny<CancellationToken>()), Times.Never);
        cartRepo.Verify(r => r.Update(It.IsAny<EcommerceCart>()), Times.Never);
        cartRepo.Verify(r => r.RemoveItems(It.IsAny<IEnumerable<EcommerceCartItem>>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpsertCart_ConcurrencyConflict_ReturnsConflictError()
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

        SetupTransaction(unitOfWork);
        cartRepo
            .Setup(r => r.TryUpdateWithVersionAsync(It.IsAny<Guid>(), It.IsAny<uint>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var request = new CreateOrUpdateCartRequest
        {
            CartId = cartId,
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1 }]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Contains("modified by another operation", result.FirstError.Description);
        Assert.Contains("try again", result.FirstError.Description);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Unit type population on cart response ────────────────────────

    [Fact]
    public async Task UpsertCart_Response_PopulatesUnitTypeFromProduct()
    {
        var service = CreateService(out _, out var inventoryRepo, out var productRepo, out var priceRepo, out _);

        var weightProduct = BuildProduct(ProductId, unitType: ArggonStores.Domain.Enums.UnitType.Weight, name: "Tomatoes");
        var unitProduct = BuildProduct(OtherProductId, unitType: ArggonStores.Domain.Enums.UnitType.Unit, name: "Milk");
        SetupAvailability(inventoryRepo, productRepo, priceRepo,
            [BuildInventory(ProductId, 100m), BuildInventory(OtherProductId, 100m)],
            [weightProduct, unitProduct],
            [
                new StoreProductPrice { ProductId = ProductId, Price = 10m },
                new StoreProductPrice { ProductId = OtherProductId, Price = 5m }
            ]);

        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductId, Quantity = 1.5m },
                new CartLineRequest { ProductId = OtherProductId, Quantity = 2 }
            ]
        };

        var result = await service.UpsertCartAsync(request, StoreId);

        Assert.False(result.IsError);
        Assert.NotNull(result.Value.Cart);
        var weightLine = result.Value.Cart.Items.Single(i => i.ProductId == ProductId);
        var unitLine = result.Value.Cart.Items.Single(i => i.ProductId == OtherProductId);
        Assert.Equal(ArggonStores.Shared.Cart.CartItem.UnitTypeWeight, weightLine.UnitType);
        Assert.Equal(ArggonStores.Shared.Cart.CartItem.UnitTypeUnit, unitLine.UnitType);
    }

    [Fact]
    public async Task GetCartById_PopulatesUnitTypeFromProduct()
    {
        var service = CreateService(out var cartRepo, out _, out var productRepo, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Tomatoes", "1234567890", 10m, 1.5m, 0.21m, 15m, 3.15m, 18.15m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);
        productRepo
            .Setup(r => r.GetUnitTypesByProductIdsAsync(StoreId, It.Is<List<Guid>>(l => l.Single() == ProductId), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ProductUnitType(ProductId, ArggonStores.Domain.Enums.UnitType.Weight)]);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        Assert.NotNull(result);
        var item = Assert.Single(result.Items);
        Assert.Equal(ArggonStores.Shared.Cart.CartItem.UnitTypeWeight, item.UnitType);
    }

    [Fact]
    public async Task GetCartById_UnitTypeLookup_IsScopedToCartStore()
    {
        var service = CreateService(out var cartRepo, out _, out var productRepo, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Tomatoes", "1234567890", 10m, 1.5m, 0.21m, 15m, 3.15m, 18.15m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        // The store-scoped lookup is the only unit-type source on the read path:
        // a product sold by another store (or by no store) yields no entry, so the
        // line must NOT inherit that other store's unit type.
        Guid? requestedStoreId = null;
        productRepo
            .Setup(r => r.GetUnitTypesByProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, List<Guid>, CancellationToken>((storeId, _, _) => requestedStoreId = storeId)
            .ReturnsAsync([]);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        Assert.NotNull(result);
        Assert.Equal(StoreId, requestedStoreId);
        productRepo.Verify(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
        var item = Assert.Single(result.Items);
        Assert.Equal(ArggonStores.Shared.Cart.CartItem.UnitTypeUnit, item.UnitType);
    }

    [Fact]
    public async Task GetCartById_ProductDeletedBetweenWriteAndRead_FallsBackToUnit()
    {
        var service = CreateService(out var cartRepo, out _, out var productRepo, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Tomatoes", "1234567890", 10m, 1.5m, 0.21m, 15m, 3.15m, 18.15m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);
        // Deleted product: the store-scoped lookup returns nothing for it.
        productRepo
            .Setup(r => r.GetUnitTypesByProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        // Documented contract (EcommerceCartItemDto.UnitType): the line survives
        // with persisted totals and a display-only "Unit" fallback.
        Assert.NotNull(result);
        var item = Assert.Single(result.Items);
        Assert.Equal(ArggonStores.Shared.Cart.CartItem.UnitTypeUnit, item.UnitType);
        Assert.Equal(15m, item.LineSubTotal);
        Assert.Equal(18.15m, item.LineTotal);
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
        var service = CreateService(out var cartRepo, out _, out var productRepo, out _, out _);

        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow, "jane@example.com", 20m, 4.20m, 24.20m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        cartRepo
            .Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);
        productRepo
            .Setup(r => r.GetUnitTypesByProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ProductUnitType(ProductId, ArggonStores.Domain.Enums.UnitType.Unit)]);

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
    // ── Tax kill-switch on stale carts (bug-taxes-flag-stale-cart-order) ──

    private static EcommerceCart BuildTaxedCart()
    {
        // Persisted while taxes were ON: 2 x 4850 = 9700 net + 2037 IVA = 11737.
        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, DateTime.UtcNow, "jane@example.com", 9700m, 2037m, 11737m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Yerba", "779", 4850m, 2m, 0.21m, 9700m, 2037m, 11737m)
        ];
        return cart;
    }

    [Theory]
    [InlineData(false, 0, 9700, 0, 9700)]
    [InlineData(true, 2037, 11737, 0.21, 11737)]
    public async Task GetCartById_StaleTaxedCart_FollowsTaxFlag(bool taxesEnabled, decimal expectedTax, decimal expectedTotal, decimal expectedRate, decimal expectedLineTotal)
    {
        var service = CreateService(out var cartRepo, out _, out var productRepo, out _, out _, new EnabledTaxPolicyStub(taxesEnabled));
        var cart = BuildTaxedCart();
        cartRepo.Setup(r => r.GetWithItemsAsync(cart.Id, It.IsAny<CancellationToken>())).ReturnsAsync(cart);
        productRepo
            .Setup(r => r.GetUnitTypesByProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await service.GetCartByIdAsync(cart.Id, StoreId);

        Assert.NotNull(result);
        Assert.Equal(9700m, result.SubTotal);
        Assert.Equal(expectedTax, result.TaxTotal);
        Assert.Equal(expectedTotal, result.Total);
        var line = Assert.Single(result.Items);
        Assert.Equal(expectedRate, line.TaxRate);
        Assert.Equal(expectedTax, line.LineTaxTotal);
        Assert.Equal(expectedLineTotal, line.LineTotal);
    }
}
