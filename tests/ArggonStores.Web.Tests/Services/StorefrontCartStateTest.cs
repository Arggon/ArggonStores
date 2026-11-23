using ArggonStores.Shared.Products;
using ArggonStores.Shared.Cart;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using System.Reflection;
using System.Text.Json;
using ArggonStores.Web.Tests;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Services;




public class StorefrontCartStateTest : IDisposable
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly Mock<IStorefrontService> _mockStorefrontService;
    private readonly Mock<ILogger<StorefrontCartState>> _logger;


    private readonly FakeTimeProvider _fakeTime = new();
    private readonly StorefrontCartState _cart;







    private TaskCompletionSource? _syncGate;
    private bool _syncGateConsumed;



    private readonly TaskCompletionSource _syncStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly PublicCartDto _serverCart;


    private readonly List<object?[]?> _setItemWrites = new();
    private readonly List<CreateOrUpdateCartRequest> _syncRequests = new();

    public StorefrontCartStateTest()
    {
        _serverCart = new PublicCartDto { Id = Guid.NewGuid() };

        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleSetItem(args));
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());

        _jsRuntime = new Mock<IJSInProcessRuntime>();
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(_module.Object);

        _mockStorefrontService = new Mock<IStorefrontService>();
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
                HandleCreateOrUpdateCartAsync(request));





        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string accessToken, string? subdomain, CancellationToken ct) =>
                HandleCreateOrUpdateCartAsync(request));



        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(null, false, false, null, false));

        _logger = new Mock<ILogger<StorefrontCartState>>();
        _cart = new StorefrontCartState(new LocalStorage(_jsRuntime.Object), _mockStorefrontService.Object, _logger.Object, new TestFeatureFlags(), _fakeTime);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose()
    {
        _cart.Dispose();
    }




    private void ArmSyncGate()
    {
        _syncGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _syncGateConsumed = false;
    }

    private ValueTask<IJSVoidResult> HandleSetItem(object?[]? args)
    {
        _setItemWrites.Add(args);

        return new ValueTask<IJSVoidResult>();
    }

    private Task<PublicCartDto> HandleCreateOrUpdateCartAsync(CreateOrUpdateCartRequest request)
    {
        _syncRequests.Add(request);
        _syncStarted.TrySetResult();

        if (_syncGate is { Task.IsCompleted: false } && !_syncGateConsumed)
        {
            _syncGateConsumed = true;
            var gate = _syncGate;
            return gate.Task.ContinueWith(_ => _serverCart, TaskScheduler.Default);
        }

        return Task.FromResult(_serverCart);
    }

    private static string PayloadOf(object?[]? setItemArgs) => setItemArgs![1]!.ToString()!;



    private static string StoredPayload(params (Guid Id, string Name, decimal Quantity, string UnitType)[] lines)
    {
        var data = new
        {
            Items = lines.Select(l => new
            {
                ProductId = l.Id.ToString(),
                ProductName = l.Name,
                Barcode = "111",
                UnitPrice = 10m,
                TaxRate = 0.21m,
                UnitType = l.UnitType,
                Quantity = l.Quantity
            }).ToArray()
        };
        return System.Text.Json.JsonSerializer.Serialize(data);
    }

    private static string StoredPayload(params (Guid Id, string Name, decimal Quantity)[] lines) =>
        StoredPayload(lines.Select(l => (l.Id, l.Name, l.Quantity, "Unit")).ToArray());




    private ValueTask<string?> HandleGetItem(object?[]? args)
    {
        var key = args?.Length > 0 ? args[0] as string : null;

        for (var i = _setItemWrites.Count - 1; i >= 0; i--)
        {
            var write = _setItemWrites[i];
            if (write != null && (write[0] as string) == key)
                return new ValueTask<string?>(PayloadOf(write));
        }

        return new ValueTask<string?>((string?)null);
    }




    private void SetItems(List<CartItem> items)
    {
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);
    }



    [Fact]
    public async Task InitializeAsync_WithStoredData_LoadsItems()
    {
        var productId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = productId.ToString(),
                    ProductName = "Item1",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m
                }
            }
        };
        var json = System.Text.Json.JsonSerializer.Serialize(data);
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(json);

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(productId, _cart.Items[0].ProductId);
        Assert.Equal("Item1", _cart.Items[0].ProductName);
        Assert.Equal(2, _cart.Items[0].Quantity);
    }



    [Fact]
    public async Task InitializeAsync_WithStoredFractionalQuantity_RestoresExactValue()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "WeightItem", 0.5m, "Weight") }));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(0.5m, _cart.Items[0].Quantity);
    }



    [Fact]
    public async Task InitializeAsync_WithInvalidStoredQuantity_DropsLineAndKeepsValidOne()
    {
        var invalidProductId = Guid.NewGuid();
        var validProductId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(
                (invalidProductId, "CorruptItem", -5m),
                (validProductId, "ValidItem", 2m)));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(validProductId, _cart.Items[0].ProductId);
        Assert.Equal("ValidItem", _cart.Items[0].ProductName);
        Assert.Equal(2m, _cart.Items[0].Quantity);
    }







    [Fact]
    public async Task InitializeAsync_CraftedUnitQuantityBeyondServerCap_ClampsToServerCap()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "CraftedItem", 9_999_999m, "Unit") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
    }



    [Fact]
    public async Task InitializeAsync_QuantityAtServerCap_HydratesUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "AtCapItem", CartLimits.MaxQuantityPerLine, "Unit") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
    }




    [Fact]
    public async Task InitializeAsync_CraftedNearMaxValueQuantity_ClampsWithoutAbortingCartLoad()
    {
        var craftedId = Guid.NewGuid();
        var validId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = craftedId.ToString(),
                    ProductName = "Crafted",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 7.9e26m
                },
                new
                {
                    ProductId = validId.ToString(),
                    ProductName = "Valid",
                    Barcode = "112",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(CartLimits.MaxQuantityPerLine, _cart.Items.Single(i => i.ProductId == craftedId).Quantity);
        Assert.Equal(2m, _cart.Items.Single(i => i.ProductId == validId).Quantity);
    }





    [Fact]
    public async Task InitializeAsync_CraftedWeightQuantityBeyondCap_ClampsToServerCap()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(new[] { (productId, "CraftedWeight", 99_999.995m, "Weight") }));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(CartLimits.MaxQuantityPerLine, line.Quantity);
        Assert.Equal(CartItem.UnitTypeWeight, line.UnitType);
    }




    [Fact]
    public async Task InitializeAsync_CraftedStockSnapshot_ClampsIntoIntRange()
    {
        var craftedStockId = Guid.NewGuid();
        var negativeStockId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = craftedStockId.ToString(),
                    ProductName = "HugeStock",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 2m,
                    Stock = 5_000_000_000m
                },
                new
                {
                    ProductId = negativeStockId.ToString(),
                    ProductName = "NegativeStock",
                    Barcode = "112",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Unit",
                    Quantity = 1m,
                    Stock = -50m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(int.MaxValue, _cart.Items.Single(i => i.ProductId == craftedStockId).Stock);
        Assert.Equal(0m, _cart.Items.Single(i => i.ProductId == negativeStockId).Stock);
    }





    [Fact]
    public async Task InitializeAsync_LegitLine_KeepsQuantityGridAndStock()
    {
        var productId = Guid.NewGuid();
        var data = new
        {
            Items = new[]
            {
                new
                {
                    ProductId = productId.ToString(),
                    ProductName = "RealItem",
                    Barcode = "111",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    UnitType = "Weight",
                    Quantity = 1.5m,
                    Stock = 40m
                }
            }
        };
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Serialize(data));

        await _cart.InitializeAsync();

        var line = Assert.Single(_cart.Items);
        Assert.Equal(1.5m, line.Quantity);
        Assert.Equal(40m, line.Stock);
    }

    [Fact]
    public async Task InitializeAsync_EmptyStorage_ReturnsEmptyList()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync((string?)null);

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
    }





    [Fact]
    public async Task InitializeAsync_Twice_LinesNotDuplicated()
    {
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload(
                (productA, "Item1", 2),
                (productB, "Item2", 3)));

        var notifications = 0;
        _cart.OnChange += () => notifications++;

        await _cart.InitializeAsync();
        await _cart.InitializeAsync();

        Assert.Equal(2, _cart.Items.Count);
        var lineA = _cart.Items.Single(i => i.ProductId == productA);
        var lineB = _cart.Items.Single(i => i.ProductId == productB);
        Assert.Equal("Item1", lineA.ProductName);
        Assert.Equal(2, lineA.Quantity);
        Assert.Equal(10m, lineA.UnitPrice);
        Assert.Equal(0.21m, lineA.TaxRate);
        Assert.Equal(CartItem.UnitTypeUnit, lineA.UnitType);
        Assert.Equal("Item2", lineB.ProductName);
        Assert.Equal(3, lineB.Quantity);



        _module.Verify(
            m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }),
            Times.Once);


        Assert.Equal(1, notifications);
    }





    [Fact]
    public async Task InitializeAsync_AfterSubdomainChange_ReReadsStorage()
    {
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();

        _cart.SetSubdomain("store-a");
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_store-a" }))
            .ReturnsAsync(StoredPayload((productA, "StoreALine", 2)));

        await _cart.InitializeAsync();
        Assert.Single(_cart.Items);
        Assert.Equal(productA, _cart.Items[0].ProductId);

        _cart.SetSubdomain("store-b");
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_store-b" }))
            .ReturnsAsync(StoredPayload((productB, "StoreBLine", 3)));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(productB, _cart.Items[0].ProductId);
        Assert.Equal("StoreBLine", _cart.Items[0].ProductName);
        Assert.Equal(3, _cart.Items[0].Quantity);
    }






    [Fact]
    public async Task InitializeAsync_WhileMutationInProgress_WaitsAndMatchesStorage()
    {
        var product = MakeStorefrontProduct();


        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleGetItem(args));

        ArmSyncGate();


        var mutation = _cart.AddItem(product);
        await _syncStarted.Task;



        var init = _cart.InitializeAsync();
        Assert.False(init.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(mutation, init);


        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(product.Name, _cart.Items[0].ProductName);
        Assert.Equal(1, _cart.Items[0].Quantity);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
    }



    [Fact]
    public async Task InitializeAsync_CorruptedStoredValue_EmptyCartAndLogsWarning()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync("{ this is not valid json");

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }



    [Fact]
    public async Task InitializeAsync_MissingStoredValue_EmptyCartAndNoWarning()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync((string?)null);

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }



    [Fact]
    public async Task AddItem_NewProduct_AddsToCart()
    {
        var product = MakeStorefrontProduct();

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(product.Price, _cart.Items[0].UnitPrice);
        Assert.Equal(1, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_ExistingProduct_MergesQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);

        await _cart.AddItem(product);
        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(2, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task AddItem_WeightProduct_UsesGridMinimum()
    {
        var product = MakeStorefrontProduct(unitType: "Weight");

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(CartItem.UnitTypeWeight, _cart.Items[0].UnitType);
        Assert.Equal(CartItem.MinWeightQuantity, _cart.Items[0].Quantity);
    }



    [Fact]
    public async Task AddItem_WeightProduct_RepeatedAddsStepByGridUnit()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product);
        Assert.Equal(0.01m, _cart.Items[0].Quantity);

        await _cart.AddItem(product);
        Assert.Equal(0.02m, _cart.Items[0].Quantity);

        await _cart.AddItem(product);
        Assert.Equal(0.03m, _cart.Items[0].Quantity);
    }



    [Fact]
    public async Task AddItem_WeightProduct_SyncPayloadCarriesExactFraction()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product);
        await _cart.AddItem(product);
        await _cart.AddItem(product);

        var lastRequest = _syncRequests[^1];
        Assert.Single(lastRequest.Items);
        Assert.Equal(product.Id, lastRequest.Items[0].ProductId);
        Assert.Equal(0.03m, lastRequest.Items[0].Quantity);
    }






    [Fact]
    public async Task AddItem_Quantity_NewWeightLine_ExactQuantity_SingleMutation()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product, 1.5m);


        Assert.Single(_cart.Items);
        Assert.Equal(product.Id, _cart.Items[0].ProductId);
        Assert.Equal(CartItem.UnitTypeWeight, _cart.Items[0].UnitType);
        Assert.Equal(1.5m, _cart.Items[0].Quantity);


        Assert.Single(_syncRequests);
        Assert.Null(_syncRequests[0].CartId);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(product.Id, _syncRequests[0].Items[0].ProductId);
        Assert.Equal(1.5m, _syncRequests[0].Items[0].Quantity);


        Assert.Empty(_setItemWrites);
        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(1.5m, line.GetProperty("Quantity").GetDecimal());
    }

    [Fact]
    public async Task AddItem_Quantity_MergesIntoExistingWeightLine_SingleMutation()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Manzanas", 0.5m, "Weight")));
        await _cart.InitializeAsync();

        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product, 1.5m);


        Assert.Single(_cart.Items);
        Assert.Equal(2.0m, _cart.Items[0].Quantity);
        Assert.Single(_syncRequests);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(2.0m, _syncRequests[0].Items[0].Quantity);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(2.0m, line.GetProperty("Quantity").GetDecimal());
    }




    [Fact]
    public async Task AddItem_Quantity_NewLine_ConflictRetryCarriesConfirmedDelta()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var weightProduct = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(weightProduct, 1.5m);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(1.5m, retryRequest.Items.Single(l => l.ProductId == weightProduct.Id).Quantity);
        Assert.Single(_cart.Items, i => i.ProductId == weightProduct.Id);
        Assert.Equal(1.5m, _cart.Items.Single(i => i.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }



    [Fact]
    public async Task AddItem_Quantity_ExistingLine_ConflictRetryReappliesConfirmedDeltaOnce()
    {
        var weightProduct = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 },

                new EcommerceCartItemDto { ProductId = weightProduct.Id, ProductName = weightProduct.Name, Quantity = 0.5m }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(weightProduct, 1.5m);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2.0m, retryRequest.Items.Single(l => l.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(2.0m, _cart.Items.Single(i => i.ProductId == weightProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }



    [Fact]
    public async Task AddItem_Quantity_SingleCall_TriggersExactlyOnePersistAndOneSync()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product, 1.5m);

        Assert.Single(_syncRequests);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
    }



    [Fact]
    public async Task AddItem_DefaultStepWeight_SingleMutationSingleSyncSinglePersist()
    {
        var product = MakeStorefrontProduct(id: Guid.NewGuid(), unitType: "Weight");

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(0.01m, _cart.Items[0].Quantity);
        Assert.Single(_syncRequests);
        Assert.Equal(0.01m, _syncRequests[0].Items[0].Quantity);

        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
    }

    [Fact]
    public async Task AddItem_InStockFalse_DoesNotAdd()
    {
        var product = MakeStorefrontProduct(inStock: false);




        var outcome = await _cart.AddItem(product);

        Assert.Equal(CartAddOutcome.OutOfStock, outcome);
        Assert.Empty(_cart.Items);
    }






    [Fact]
    public async Task AddItem_Concurrent_SecondWaitsForServerSync()
    {
        var product = MakeStorefrontProduct();

        ArmSyncGate();


        var first = _cart.AddItem(product);
        await _syncStarted.Task;



        var second = _cart.AddItem(product);
        Assert.False(second.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(first, second);



        Assert.Equal(2, _syncRequests.Count);
        Assert.Null(_syncRequests[0].CartId);
        Assert.Single(_syncRequests[0].Items);
        Assert.Equal(product.Id, _syncRequests[0].Items[0].ProductId);
        Assert.Equal(1m, _syncRequests[0].Items[0].Quantity);
        Assert.Equal(_serverCart.Id, _syncRequests[1].CartId);
        Assert.Single(_syncRequests[1].Items);
        Assert.Equal(2m, _syncRequests[1].Items[0].Quantity);


        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        Assert.Single(_cart.Items);
        Assert.Equal(2, _cart.Items[0].Quantity);



        await _cart.FlushPendingPersistAsync();
        Assert.Single(_setItemWrites);
        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(2m, line.GetProperty("Quantity").GetDecimal());
    }







    [Fact]
    public async Task FlushPendingPersistAsync_PersistThrows_SurfacesFailureToCaller()
    {
        var product = MakeStorefrontProduct();
        await _cart.AddItem(product);
        Assert.Empty(_setItemWrites);

        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Throws(new JSException("storage unavailable"));

        await Assert.ThrowsAnyAsync<Exception>(() => _cart.FlushPendingPersistAsync());


        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);



        Assert.Single(_cart.Items);
        await _cart.FlushPendingPersistAsync();
        Assert.Empty(_setItemWrites);
    }

    [Fact]
    public async Task RemoveItem_ExistingItem_RemovesFromCart()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Single(_cart.Items);

        await _cart.RemoveItem(productId);

        Assert.Empty(_cart.Items);
    }

    [Fact]
    public async Task RemoveItem_NonexistentId_DoesNothing()
    {
        var product = MakeStorefrontProduct();
        await _cart.AddItem(product);

        await _cart.RemoveItem(Guid.NewGuid());

        Assert.Single(_cart.Items);
    }



    [Fact]
    public async Task UpdateQuantity_ValidProduct_UpdatesQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        await _cart.UpdateQuantity(productId, 5);

        Assert.Equal(5, _cart.Items[0].Quantity);
    }

    [Fact]
    public async Task UpdateQuantity_ZeroOrNegative_RemovesItem()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        await _cart.UpdateQuantity(productId, 0);

        Assert.Empty(_cart.Items);
    }











    [Fact]
    public async Task SyncCore_OffGridPersistedWeightLine_UpsertsSnappedQuantity()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.555m, "Weight")));

        await _cart.InitializeAsync();

        Assert.Single(_cart.Items);
        Assert.Equal(1.555m, _cart.Items[0].Quantity);

        await _cart.UpdateQuantity(productId, 1.555m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(productId, request.Items[0].ProductId);
        Assert.Equal(1.56m, request.Items[0].Quantity);
        Assert.Equal(1.56m, _cart.Items[0].Quantity);

        Assert.Empty(_cart.LineErrors);
    }



    [Fact]
    public async Task SyncCore_TwoDecimalPersistedWeightLine_SyncsUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.55m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 1.55m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(1.55m, request.Items[0].Quantity);
        Assert.Equal(1.55m, _cart.Items[0].Quantity);
        Assert.Empty(_cart.LineErrors);
    }



    [Fact]
    public async Task SyncCore_OnStepPersistedWeightLine_IsSyncedUnchanged()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 0.5m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 0.5m);

        var request = Assert.Single(_syncRequests);
        Assert.Single(request.Items);
        Assert.Equal(0.5m, request.Items[0].Quantity);
        Assert.Equal(0.5m, _cart.Items[0].Quantity);
    }




    [Fact]
    public async Task SyncCore_SubGridPersistedLine_IsDroppedWithoutServerUpsert()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Migas", 0.004m, "Weight")));

        await _cart.InitializeAsync();
        Assert.Single(_cart.Items);

        await _cart.UpdateQuantity(productId, 0.004m);

        Assert.Empty(_cart.Items);
        Assert.Empty(_syncRequests);
        Assert.Empty(_cart.LineErrors);
    }



    [Fact]
    public async Task SyncCore_OffGridPersistedWeightLine_PersistsSnappedValue()
    {
        var productId = Guid.NewGuid();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync(StoredPayload((productId, "Queso", 1.555m, "Weight")));

        await _cart.InitializeAsync();
        await _cart.UpdateQuantity(productId, 1.555m);
        await _cart.FlushPendingPersistAsync();

        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var line = stored.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal(1.56m, line.GetProperty("Quantity").GetDecimal());
    }



    [Fact]
    public async Task ClearCart_EmptiesItems()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        Assert.Equal(2, _cart.Items.Count);

        await _cart.ClearCart();

        Assert.Empty(_cart.Items);
    }




    [Fact]
    public async Task ClearCartAfterOrder_EmptiesItems_ReleasesIdentity_AndNeverCallsDelete()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        await _cart.ClearCartAfterOrder();

        Assert.Empty(_cart.Items);
        Assert.Null(_cart.CurrentCartId);
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);


        PublicCartDto? revived = null;
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => revived = new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        Assert.NotNull(revived);
        Assert.Equal(revived!.Id, _cart.CurrentCartId);
    }



    [Fact]
    public void GetSubTotal_SumsLineTotals()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2 },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3 },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetSubTotal();

        Assert.Equal(35m, result);
    }

    [Fact]
    public void GetTaxTotal_SumsLineTaxes()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, TaxRate = 0.21m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = 5m, Quantity = 3, TaxRate = 0.10m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetTaxTotal();


        Assert.Equal(5.70m, result);
    }

    [Fact]
    public void GetTotal_ReturnsSubTotalPlusTax()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2, TaxRate = 0.21m },
        };
        var field = typeof(CartStateBase<CartItem>).GetField("_items",
            BindingFlags.Instance | BindingFlags.NonPublic);
        field?.SetValue(_cart, items);

        var result = _cart.GetTotal();


        Assert.Equal(24.20m, result);
    }






    [Fact]
    public void GetSubTotal_CraftedLinesNearMaxValue_SaturatesInsteadOfThrowing()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 2m },
            new() { ProductId = Guid.NewGuid(), ProductName = "B", UnitPrice = decimal.MaxValue, Quantity = 2m },
        };
        SetItems(items);

        var result = _cart.GetSubTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTaxTotal_CraftedMagnitudes_SaturatesInsteadOfThrowing()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 3m, TaxRate = 2m },
        };
        SetItems(items);

        var result = _cart.GetTaxTotal();

        Assert.Equal(decimal.MaxValue, result);
    }

    [Fact]
    public void GetTotal_SaturatedSubtotalAndTax_DoesNotThrow()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = decimal.MaxValue, Quantity = 1m, TaxRate = 1m },
        };
        SetItems(items);


        Assert.Equal(decimal.MaxValue, _cart.GetTotal());
    }

    [Fact]
    public void GetTaxTotal_NegativeCraftedTaxRate_FloorsAtZero()
    {
        var items = new List<CartItem>
        {
            new() { ProductId = Guid.NewGuid(), ProductName = "A", UnitPrice = 10m, Quantity = 2m, TaxRate = -1m },
        };
        SetItems(items);

        Assert.Equal(0m, _cart.GetTaxTotal());

        Assert.Equal(20m, _cart.GetSubTotal());
    }




    [Fact]
    public async Task AddItem_ExistingLine_CraftedQuantityNearMaxValue_SaturatesWithoutThrowing()
    {
        var product = MakeStorefrontProduct();
        SetItems(new List<CartItem>
        {
            new() { ProductId = product.Id, ProductName = product.Name, UnitType = product.UnitType, UnitPrice = product.Price, Quantity = decimal.MaxValue }
        });

        await _cart.AddItem(product, 1m);

        Assert.Equal(decimal.MaxValue, _cart.Items[0].Quantity);
    }



    [Fact]
    public async Task OnChange_FiresOnMutation()
    {
        var changed = false;
        _cart.OnChange += () => changed = true;

        await _cart.AddItem(MakeStorefrontProduct());

        Assert.True(changed);
    }



    [Fact]
    public async Task SyncCartWithServer_CallsCreateOrUpdate()
    {
        var product = MakeStorefrontProduct();

        await _cart.AddItem(product);

        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
    }

    [Fact]
    public async Task SyncCartWithServer_EmptyCart_CallsDelete()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);


        _mockStorefrontService.Reset();
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });




        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.NotNull(_cart.CurrentCartId);


        await _cart.ClearCart();

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>()),
            Times.AtLeastOnce);
    }



    private static ApiException ConflictError() => new(
        (int)System.Net.HttpStatusCode.Conflict,
        "The cart was modified by another operation. Please try again.",
        "POST /api/storefront/carts failed");

    private static ApiException NotFoundError() => new(
        (int)System.Net.HttpStatusCode.NotFound,
        string.Empty,
        "POST /api/storefront/carts failed");

    private readonly Queue<Task<PublicCartDto>> _upsertOutcomes = new();

    private void EnqueueUpsertSuccess(PublicCartDto cart) => _upsertOutcomes.Enqueue(Task.FromResult(cart));

    private void EnqueueUpsertConflict() => _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(ConflictError()));

    private void EnqueueUpsertNotFound() => _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(NotFoundError()));





    private void InstallQueuedUpsertHandler()
    {
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string? subdomain, CancellationToken ct) =>
            {
                _syncRequests.Add(request);
                return _upsertOutcomes.Dequeue();
            });
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsCustomerAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Returns((CreateOrUpdateCartRequest request, string accessToken, string? subdomain, CancellationToken ct) =>
            {
                _syncRequests.Add(request);
                return _upsertOutcomes.Dequeue();
            });
    }



    private void SetupServerCartReads(params PublicCartDto[] carts)
    {
        var remaining = new Queue<PublicCartDto>(carts);
        _mockStorefrontService
            .Setup(s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid cartId, string? subdomain, CancellationToken ct) => new QueryResult<PublicCartDto>(
                remaining.Dequeue(), false, false, null, false));
    }






    [Fact]
    public async Task SyncCartWithServer_ConflictThenSuccess_KeepsVisitorLineOnce()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);



        Assert.Equal(3, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Single(_cart.Items, i => i.ProductId == existingProduct.Id);
        var visitorLine = _cart.Items.Single(i => i.ProductId == visitorProduct.Id);
        Assert.Equal(1, visitorLine.Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);



        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(3, retryRequest.Items.Count);
        Assert.Single(retryRequest.Items, l => l.ProductId == serverOnlyProduct);
        Assert.Single(retryRequest.Items, l => l.ProductId == existingProduct.Id);
        Assert.Single(retryRequest.Items, l => l.ProductId == visitorProduct.Id);


        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }






    [Fact]
    public async Task SyncCartWithServer_ConflictPersists_AdoptsServerState()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverProduct = Guid.NewGuid();
        var adoptedProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 2 }
            ]
        };
        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 5 },
                new EcommerceCartItemDto { ProductId = adoptedProduct, ProductName = "OtherWriter", Quantity = 1 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(refreshedCart, adoptedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);



        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(5, _cart.Items.Single(i => i.ProductId == serverProduct).Quantity);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == adoptedProduct).Quantity);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == visitorProduct.Id);


        Assert.Equal(adoptedCart.Id, _cart.CurrentCartId);

        await _cart.FlushPendingPersistAsync();


        using var stored = System.Text.Json.JsonDocument.Parse(PayloadOf(_setItemWrites[^1]));
        var storedLines = stored.RootElement.GetProperty("Items").EnumerateArray().ToList();
        Assert.Equal(2, storedLines.Count);
        Assert.Equal(5m, storedLines.Single(l => l.GetProperty("ProductId").GetString() == serverProduct.ToString())
            .GetProperty("Quantity").GetDecimal());
        Assert.Single(storedLines, l => l.GetProperty("ProductId").GetString() == adoptedProduct.ToString());


        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }





    [Fact]
    public async Task SyncCartWithServer_CartDeletedElsewhere_RecreatesCart()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var recreatedCart = new PublicCartDto { Id = Guid.NewGuid() };
        EnqueueUpsertNotFound();
        EnqueueUpsertSuccess(recreatedCart);
        InstallQueuedUpsertHandler();

        var extraProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(extraProduct);

        Assert.Equal(recreatedCart.Id, _cart.CurrentCartId);
        Assert.Equal(2, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == productId);
        Assert.Single(_cart.Items, i => i.ProductId == extraProduct.Id);


        Assert.Equal(_serverCart.Id, _syncRequests[^2].CartId);
        Assert.Null(_syncRequests[^1].CartId);
    }






    [Fact]
    public async Task SyncCartWithServer_ConflictDuringUpdateQuantity_RetryCarriesIntendedQuantityOnce()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.UpdateQuantity(productId, 5);


        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(productId, retryRequest.Items[0].ProductId);
        Assert.Equal(5m, retryRequest.Items[0].Quantity);


        Assert.Single(_cart.Items);
        Assert.Equal(5, _cart.Items[0].Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);


        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }





    [Fact]
    public async Task SyncCartWithServer_ConflictDuringRemoveItem_RetryDoesNotResurrectRemovedLine()
    {
        var removedProductId = Guid.NewGuid();
        var keptProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedProductId));
        await _cart.AddItem(MakeStorefrontProduct(id: keptProductId));
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = removedProductId, ProductName = "RemovedLine", Quantity = 3 },
                new EcommerceCartItemDto { ProductId = Guid.NewGuid(), ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.RemoveItem(removedProductId);


        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(keptProductId, retryRequest.Items[0].ProductId);
        Assert.DoesNotContain(retryRequest.Items, l => l.ProductId == removedProductId);


        Assert.Single(_cart.Items);
        Assert.Equal(keptProductId, _cart.Items[0].ProductId);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }





    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_ConcurrentServerAddOfSameProduct_MergesDeltaOnce()
    {
        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [

                new EcommerceCartItemDto { ProductId = visitorProduct.Id, ProductName = visitorProduct.Name, Quantity = 1 },
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 2 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();


        await _cart.AddItem(visitorProduct);



        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == visitorProduct.Id).Quantity);
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == serverOnlyProduct).Quantity);



        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(2, _cart.Items.Single(i => i.ProductId == visitorProduct.Id).Quantity);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }



    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_ServerLacksProduct_AppendsOnce()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = existingProduct.Id, ProductName = existingProduct.Name, Quantity = 1 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var newProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(newProduct);

        var retryRequest = _syncRequests[^1];
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(1m, retryRequest.Items.Single(l => l.ProductId == newProduct.Id).Quantity);
        Assert.Single(retryRequest.Items, l => l.ProductId == newProduct.Id);

        Assert.Single(_cart.Items, i => i.ProductId == newProduct.Id);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == newProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }




    [Fact]
    public async Task SyncCartWithServer_SecondConflictDuringUpdate_AdoptsServerState()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };
        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverProduct, ProductName = "ServerLine", Quantity = 7 },
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 4 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(refreshedCart, adoptedCart);
        InstallQueuedUpsertHandler();

        await _cart.UpdateQuantity(productId, 5);



        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(7, _cart.Items.Single(i => i.ProductId == serverProduct).Quantity);
        Assert.Equal(4, _cart.Items.Single(i => i.ProductId == productId).Quantity);




        Assert.Equal(adoptedCart.Id, _cart.CurrentCartId);
        Assert.Equal(3, _syncRequests.Count);
        Assert.Equal(_serverCart.Id, _syncRequests[1].CartId);
        Assert.Equal(_serverCart.Id, _syncRequests[2].CartId);


        _mockStorefrontService.Verify(
            s => s.GetCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }








    [Fact]
    public async Task SyncCartWithServer_ConflictDuringBareSync_AdoptsLocalStateVerbatim()
    {
        var localProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(localProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 4 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();







        _cart.SetCustomerToken("customer-token");
        await _cart.SyncCartWithServer();



        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Single(retryRequest.Items);
        Assert.Equal(localProduct.Id, retryRequest.Items[0].ProductId);
        Assert.Equal(1m, retryRequest.Items[0].Quantity);
        Assert.DoesNotContain(retryRequest.Items, l => l.ProductId == serverOnlyProduct);


        Assert.Single(_cart.Items);
        Assert.Equal(localProduct.Id, _cart.Items[0].ProductId);
        Assert.Equal(1, _cart.Items[0].Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }






    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_PreExistingModifiedLine_KeepsServerQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);



        await _cart.UpdateQuantity(productId, 3);
        Assert.Equal(3, _cart.Items.Single(i => i.ProductId == productId).Quantity);

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [

                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 5 }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var newProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(newProduct);



        var retryRequest = _syncRequests[^1];
        Assert.Equal(_serverCart.Id, retryRequest.CartId);
        Assert.Equal(2, retryRequest.Items.Count);
        Assert.Equal(5m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
        Assert.Equal(1m, retryRequest.Items.Single(l => l.ProductId == newProduct.Id).Quantity);


        Assert.Equal(2, _cart.Items.Count);
        Assert.Equal(5, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == newProduct.Id).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }




    [Fact]
    public async Task SyncCartWithServer_ConflictDuringAdd_WeightProduct_MergesFractionalDelta()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product);
        Assert.Equal(0.01m, _cart.Items.Single(i => i.ProductId == productId).Quantity);


        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = product.Name, Quantity = 1m }
            ]
        };
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        await _cart.AddItem(product);


        var retryRequest = _syncRequests[^1];
        Assert.Single(retryRequest.Items);
        Assert.Equal(1.01m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
        Assert.Equal(1.01m, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.Equal(retryCart.Id, _cart.CurrentCartId);
    }





    private readonly Queue<Func<Guid, Task>> _deleteOutcomes = new();

    private void InstallQueuedDeleteHandler()
    {
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns((Guid cartId, string? subdomain, CancellationToken ct) =>
                _deleteOutcomes.Dequeue()(cartId));
    }

    private void EnqueueDeleteSuccess() =>
        _deleteOutcomes.Enqueue(_ => Task.CompletedTask);

    private void EnqueueDeleteFailure(Exception ex) =>
        _deleteOutcomes.Enqueue(_ => Task.FromException(ex));




    private async Task ClearCartWithFailedDelete(Exception exception)
    {
        InstallQueuedDeleteHandler();
        EnqueueDeleteFailure(exception);
        await _cart.ClearCart();
    }

    private static ApiException ServerError() => new(
        (int)System.Net.HttpStatusCode.InternalServerError,
        string.Empty,
        "DELETE /api/storefront/carts failed");




    [Fact]
    public async Task ClearCart_FailingDelete_DoesNotThrowAndRetainsIdentity()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));


        var exception = await Record.ExceptionAsync(() => _cart.ClearCart());
        Assert.Null(exception);


        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.Empty(_cart.Items);
    }




    [Fact]
    public async Task EmptyCartSync_AfterFailedDelete_RetriesSameIdAndClearsIdentityOnSuccess()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        EnqueueDeleteSuccess();

        await _cart.ClearCart();


        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        Assert.Null(_cart.CurrentCartId);


        _logger.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString().Contains("Retrying pending server-cart delete")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }




    [Fact]
    public async Task DeleteResponding404_ClearsIdentityAndStopsRetrying()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        InstallQueuedDeleteHandler();

        await ClearCartWithFailedDelete(ServerError());
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        EnqueueDeleteFailure(NotFoundError());
        await _cart.ClearCart();

        Assert.Null(_cart.CurrentCartId);


        await _cart.ClearCart();

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }





    [Fact]
    public async Task AddItem_AfterFailedDelete_UpsertsSameServerCartAndNoSpuriousDelete()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        await ClearCartWithFailedDelete(new HttpRequestException("network down"));

        var syncRequestsBefore = _syncRequests.Count;
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));


        var upsertRequest = _syncRequests[syncRequestsBefore];
        Assert.Equal(_serverCart.Id, upsertRequest.CartId);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);
        Assert.Single(_cart.Items);





        var syncRequestsBeforeBareSync = _syncRequests.Count;
        await _cart.SyncCartWithServer();



        Assert.Equal(syncRequestsBeforeBareSync, _syncRequests.Count);
        Assert.All(_syncRequests.Skip(syncRequestsBefore), r => Assert.Equal(_serverCart.Id, r.CartId));

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }






    private void ArrangeConflictServingServerCart(PublicCartDto refreshedCart)
    {
        var retryCart = new PublicCartDto { Id = Guid.NewGuid() };

        EnqueueUpsertConflict();
        EnqueueUpsertSuccess(retryCart);
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();
    }






    [Fact]
    public async Task ConflictResolution_ServerWeightLine_UsesDtoUnitType_KeepsWeightUnitType()
    {
        var weightProductId = Guid.NewGuid();



        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto
                {
                    ProductId = weightProductId,
                    ProductName = "Tomatoes",
                    UnitPrice = 10m,
                    TaxRate = 0.21m,
                    Quantity = 1.5m,
                    UnitType = CartItem.UnitTypeWeight
                }
            ]
        };
        ArrangeConflictServingServerCart(refreshedCart);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var weightLine = _cart.Items.Single(i => i.ProductId == weightProductId);
        Assert.Equal(CartItem.UnitTypeWeight, weightLine.UnitType);
        Assert.Equal(1.5m, weightLine.Quantity);
        Assert.Equal("1.5 kg", Formatting.FormatQuantity(weightLine.Quantity, weightLine.UnitType));
        Assert.Equal(0.01m, CartItem.QuantityGridFor(weightLine.UnitType));
    }



    [Fact]
    public async Task ConflictResolution_ServerUnitLine_UsesDtoUnitType_RendersTimesN()
    {
        var unitProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto
                {
                    ProductId = unitProductId,
                    ProductName = "Canned Beans",
                    Quantity = 3,
                    UnitType = CartItem.UnitTypeUnit
                }
            ]
        };
        ArrangeConflictServingServerCart(refreshedCart);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        var line = _cart.Items.Single(i => i.ProductId == unitProductId);
        Assert.Equal(CartItem.UnitTypeUnit, line.UnitType);
        Assert.Equal(3, line.Quantity);
        Assert.Equal("3", Formatting.FormatQuantity(line.Quantity, line.UnitType));
    }



    [Fact]
    public async Task StorageKey_IncludesSubdomain()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        await _cart.FlushPendingPersistAsync();

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(
                "setItem",
                It.Is<object?[]?>(args =>
                    args != null && args.Any(a => a != null && a.ToString() != null && a.ToString()!.Contains("storefront_cart_test-store")))),
            Times.AtLeastOnce);
    }



    private void EnqueueUpsertFailure(Exception ex) =>
        _upsertOutcomes.Enqueue(Task.FromException<PublicCartDto>(ex));

    private static ApiException StockRejectionError() => new(
        (int)System.Net.HttpStatusCode.BadRequest,
        """{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2}""",
        "Bad Request");



    private static ApiException StockRejectionProblemDetailsError(decimal availableQuantity) => new(
        (int)System.Net.HttpStatusCode.BadRequest,
        $$"""{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"code":"insufficient-stock","availableQuantity":{{availableQuantity.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""",
        "Bad Request");

    [Fact]
    public async Task SyncFailure_StructuredInsufficientStockCode_ClassifiesByCodeAndPrefersServerQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(2, error.ServerQuantity);
        Assert.Contains("2", error.DisplayMessage);
    }




    [Fact]
    public async Task SyncFailure_StructuredCodeWithoutServerQuantity_ClassifiesWithoutLocalQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        var ex = new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"One or more validation errors occurred.","status":400,"code":"insufficient-stock"}""",
            "Bad Request");
        EnqueueUpsertFailure(ex);

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Null(error.ServerQuantity);
    }

    [Fact]
    public async Task SyncFailure_StructuredCodeWithZeroServerQuantity_DoesNotFallBackToLocalStock()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        var ex = new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            $$"""{"title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":0}""",
            "Bad Request");
        EnqueueUpsertFailure(ex);

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Null(error.ServerQuantity);
        Assert.DoesNotContain("5", error.DisplayMessage);
    }




    private static ApiException CodedRejectionForProduct(
        string code,
        Guid productId,
        decimal? availableQuantity = null,
        decimal? requestedQuantity = null)
    {
        var extensions = new Dictionary<string, object?>
        {
            ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            ["title"] = "One or more validation errors occurred.",
            ["status"] = 400,
            ["code"] = code,
            ["productId"] = productId.ToString()
        };
        if (availableQuantity.HasValue)
            extensions["availableQuantity"] = availableQuantity.Value;
        if (requestedQuantity.HasValue)
            extensions["requestedQuantity"] = requestedQuantity.Value;

        return new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            JsonSerializer.Serialize(extensions),
            "Bad Request");
    }






    [Fact]
    public async Task SyncFailure_RejectionNamesDifferentProduct_AttachesToRejectedLine()
    {
        var staleProductId = Guid.NewGuid();
        var editedProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: staleProductId, stock: 1));
        await _cart.AddItem(MakeStorefrontProduct(id: editedProductId, stock: 10));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", staleProductId, availableQuantity: 1, requestedQuantity: 40));

        await _cart.UpdateQuantity(editedProductId, 2);

        Assert.Single(_cart.LineErrors, e => e.Key == staleProductId);
        Assert.False(_cart.LineErrors.ContainsKey(editedProductId));
        var error = _cart.LineErrors[staleProductId];
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(1, error.ServerQuantity);
    }


    [Fact]
    public async Task SyncFailure_QuantityTooLargeNamesDifferentProduct_AttachesToRejectedLine()
    {
        var staleProductId = Guid.NewGuid();
        var editedProductId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: staleProductId, stock: 10));
        await _cart.AddItem(MakeStorefrontProduct(id: editedProductId, stock: 10));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "quantity-too-large", staleProductId, requestedQuantity: 99999));

        await _cart.UpdateQuantity(editedProductId, 2);

        Assert.Single(_cart.LineErrors, e => e.Key == staleProductId);
        Assert.False(_cart.LineErrors.ContainsKey(editedProductId));
        var error = _cart.LineErrors[staleProductId];
        Assert.Equal("quantity-too-large", error.Code);
        Assert.Null(error.ServerQuantity);
    }



    [Fact]
    public async Task SyncFailure_InsufficientStockMessage_IncludesRequestedQuantity()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", productId, availableQuantity: 2, requestedQuantity: 5));

        await _cart.UpdateQuantity(productId, 5);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal(2, error.ServerQuantity);
        Assert.Contains("pediste 5", error.DisplayMessage);
        Assert.Contains("quedan 2", error.DisplayMessage);
    }


    [Fact]
    public async Task SyncFailure_InsufficientStockWithoutRequestedQuantity_KeepsBareRemainingCopy()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Contains("solo quedan 2", error.DisplayMessage);
        Assert.DoesNotContain("pediste", error.DisplayMessage);
    }




    [Fact]
    public async Task SyncFailure_RejectionNamesUnknownProduct_FallsBackToPendingLine()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(CodedRejectionForProduct(
            "insufficient-stock", Guid.NewGuid(), availableQuantity: 2, requestedQuantity: 5));

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors, e => e.Key == productId);
        Assert.Equal("insufficient-stock", _cart.LineErrors[productId].Code);
    }



    [Fact]
    public async Task SyncFailure_RejectionWithMalformedProductId_FallsBackToPendingLine()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"title":"Bad Request","status":400,"code":"insufficient-stock","productId":"not-a-guid","availableQuantity":2}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors, e => e.Key == productId);
        Assert.Equal("insufficient-stock", _cart.LineErrors[productId].Code);
        Assert.Equal(2, _cart.LineErrors[productId].ServerQuantity);
    }







    [Fact]
    public async Task SyncFailure_UncodedStockTextInMessage_ClassifiesAsGeneric()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            "Insufficient stock for Test Product.",
            "Insufficient stock for Test Product."));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(error.ServerQuantity);
        Assert.Contains("No se pudo guardar el carrito", error.DisplayMessage);
    }





    [Fact]
    public async Task SyncFailure_UncodedProblemDetailsWithDetail_ShowsServerDetail()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"detail":"Invalid quantity for Tomatoes: multiples of 0.5 only."}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(error.ServerQuantity);
        Assert.Contains("multiples of 0.5 only", error.DisplayMessage);
    }



    [Fact]
    public async Task SyncFailure_UncodedProblemDetailsWithEmptyDetail_ShowsGenericMessage()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"detail":"   "}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Equal("No se pudo guardar el carrito. Volvé a intentarlo.", error.DisplayMessage);
    }



    [Fact]
    public async Task SyncFailure_CodedError_KeepsDedicatedMessage_IgnoringServerDetail()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(new ApiException(
            (int)System.Net.HttpStatusCode.BadRequest,
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Bad Request","status":400,"code":"insufficient-stock","availableQuantity":2,"detail":"Raw english detail."}""",
            "Bad Request"));

        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.DoesNotContain("Raw english detail", error.DisplayMessage);
        Assert.Contains("suficiente stock", error.DisplayMessage);
    }




    [Fact]
    public async Task SyncFailure_Non409_PopulatesLineErrorForAffectedLine()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);
        Assert.Empty(_cart.LineErrors);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());

        await _cart.UpdateQuantity(productId, 3);

        Assert.Single(_cart.LineErrors);
        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.DisplayMessage));


        _logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => true),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }



    [Fact]
    public async Task SyncFailure_SuccessfulSyncAfterwards_ClearsLineError()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);

        Assert.Empty(_cart.LineErrors);
    }




    [Fact]
    public async Task ApplyServerQuantity_AppliesKnownQuantityAndClearsError()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.ApplyServerQuantity(productId);

        Assert.Empty(_cart.LineErrors);
        Assert.Equal(2m, _cart.Items.Single(i => i.ProductId == productId).Quantity);


        var retryRequest = _syncRequests[^1];
        Assert.Equal(2m, retryRequest.Items.Single(l => l.ProductId == productId).Quantity);
    }



    [Fact]
    public async Task RemoveItem_WithLineError_ClearsErrorEntry()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());
        await _cart.UpdateQuantity(productId, 3);
        Assert.Single(_cart.LineErrors, e => e.Key == productId);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.RemoveItem(productId);

        Assert.Empty(_cart.LineErrors);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
    }



    [Fact]
    public async Task SyncFailure_WithoutApplicableProduct_SetsCartLevelError()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        Assert.Null(_cart.CartError);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());





        _cart.SetCustomerToken("customer-token");

        await _cart.SyncCartWithServer();

        Assert.Empty(_cart.LineErrors);
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code);
        Assert.Equal("No pudimos guardar tu carrito. Intentalo de nuevo.", _cart.CartError.DisplayMessage);
    }


    [Fact]
    public async Task SyncFailure_SuccessfulRetry_ClearsCartLevelError()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionError());


        _cart.SetCustomerToken("customer-token");
        await _cart.SyncCartWithServer();
        Assert.NotNull(_cart.CartError);

        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.SyncCartWithServer();

        Assert.Null(_cart.CartError);
    }



    [Fact]
    public async Task EmptyCartDeleteFailure_SetsCartLevelError_SuccessfulRetryClears()
    {
        var productId = Guid.NewGuid();
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("network down"));
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code);

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        Assert.Null(_cart.CartError);
    }



    private static ApiException RateLimitError(string? retryAfter) => new(
        (int)System.Net.HttpStatusCode.TooManyRequests,
        """{"title":"Too Many Requests","status":429}""",
        "Too Many Requests")
    {
        RetryAfter = retryAfter
    };




    [Fact]
    public async Task SyncFailure_429WithRetryAfter_ShowsPacedMessageAndSuppressesSyncUntilWindowPasses()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));
        Assert.Null(_cart.CartError);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(RateLimitError("60"));
        await _cart.UpdateQuantity(productId, 3);

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("60", _cart.CartError.DisplayMessage);
        Assert.DoesNotContain("No se pudo guardar el carrito", _cart.CartError.DisplayMessage);
        Assert.Equal(_fakeTime.GetUtcNow() + TimeSpan.FromSeconds(60), _cart.RateLimitedUntil);


        _mockStorefrontService.Invocations.Clear();
        await _cart.UpdateQuantity(productId, 4);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(4m, _cart.Items.Single(i => i.ProductId == productId).Quantity);
        Assert.NotNull(_cart.CartError);


        _fakeTime.Advance(TimeSpan.FromSeconds(60));
        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }



    [Fact]
    public async Task EmptyCartDelete_429WithRetryAfter_SuppressesDeleteRetryUntilWindowPasses()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError("30"));
        await _cart.RemoveItem(productId);

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("30", _cart.CartError.DisplayMessage);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        _mockStorefrontService.Invocations.Clear();
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);


        _fakeTime.Advance(TimeSpan.FromSeconds(30));
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
    }





    [Fact]
    public async Task EmptyCartDelete_429WithHttpDateRetryAfter_ArmsWindowAndSuppressesDeleteRetryUntilDate()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));


        var retryAt = _fakeTime.GetUtcNow().AddSeconds(90);
        retryAt = retryAt.AddTicks(-(retryAt.Ticks % TimeSpan.TicksPerSecond));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError(retryAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        await _cart.RemoveItem(productId);

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("90", _cart.CartError.DisplayMessage);
        Assert.Equal(retryAt, _cart.RateLimitedUntil);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        _mockStorefrontService.Invocations.Clear();
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);


        _fakeTime.Advance(TimeSpan.FromSeconds(90));
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }





    [Fact]
    public async Task EmptyCartDelete_429WithoutRetryAfter_KeepsGenericPendingDeletePath()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(RateLimitError(retryAfter: null));
        await _cart.RemoveItem(productId);

        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-sync-failed", _cart.CartError!.Code);
        Assert.Null(_cart.RateLimitedUntil);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        _mockStorefrontService.Invocations.Clear();
        _mockStorefrontService
            .Setup(s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(_serverCart.Id, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cart.CurrentCartId);
        Assert.Null(_cart.CartError);
    }






    [Fact]
    public async Task ConflictRetry_429WithRetryAfter_ArmsWindowAndRetainsMergedPayload()
    {
        var existingProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(existingProduct);
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        var serverOnlyProduct = Guid.NewGuid();
        var refreshedCart = new PublicCartDto
        {
            Id = _serverCart.Id,
            Items =
            [
                new EcommerceCartItemDto { ProductId = serverOnlyProduct, ProductName = "ServerLine", Quantity = 1 }
            ]
        };

        EnqueueUpsertConflict();
        EnqueueUpsertFailure(RateLimitError("45"));
        SetupServerCartReads(refreshedCart);
        InstallQueuedUpsertHandler();

        var visitorProduct = MakeStorefrontProduct(id: Guid.NewGuid());
        await _cart.AddItem(visitorProduct);



        Assert.Equal(3, _cart.Items.Count);
        Assert.Single(_cart.Items, i => i.ProductId == serverOnlyProduct);
        Assert.Single(_cart.Items, i => i.ProductId == visitorProduct.Id);
        Assert.NotNull(_cart.CartError);
        Assert.Equal("cart-rate-limited", _cart.CartError!.Code);
        Assert.Contains("45", _cart.CartError.DisplayMessage);
        Assert.Equal(_fakeTime.GetUtcNow() + TimeSpan.FromSeconds(45), _cart.RateLimitedUntil);

        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);


        _mockStorefrontService.Invocations.Clear();
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal(4, _cart.Items.Count);
        Assert.NotNull(_cart.CartError);


        _fakeTime.Advance(TimeSpan.FromSeconds(45));
        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        var retryRequest = _syncRequests[^1];
        Assert.Equal(4, retryRequest.Items.Count);
        Assert.Single(retryRequest.Items, l => l.ProductId == serverOnlyProduct);
        Assert.Single(retryRequest.Items, l => l.ProductId == visitorProduct.Id);
        Assert.Null(_cart.CartError);
        Assert.Null(_cart.RateLimitedUntil);
    }



    [Fact]
    public async Task SyncFailure_429WithoutRetryAfter_KeepsExistingGenericPath()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, stock: 5));

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(RateLimitError(retryAfter: null));
        await _cart.UpdateQuantity(productId, 3);

        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("cart-sync-failed", error.Code);
        Assert.Null(_cart.RateLimitedUntil);
        Assert.Null(_cart.CartError);


        EnqueueUpsertSuccess(new PublicCartDto { Id = Guid.NewGuid() });
        await _cart.UpdateQuantity(productId, 2);
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        Assert.Empty(_cart.LineErrors);
    }






    [Fact]
    public async Task RemoveItem_DeleteButtonPath_CapturesUndoSnapshotAndNotifies()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);

        var notifications = 0;
        _cart.OnPendingUndoChanged += () => notifications++;

        await _cart.RemoveItem(productId);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(productId, snapshot!.ProductId);
        Assert.Equal(product.Name, snapshot.ProductName);
        Assert.Equal(1, snapshot.Quantity);
        Assert.Equal(CartItem.UnitTypeUnit, snapshot.UnitType);
        Assert.Equal(product.Price, snapshot.UnitPrice);
        Assert.Equal(product.TaxRate, snapshot.TaxRate);
        Assert.Equal(1, notifications);
    }



    [Fact]
    public async Task UpdateQuantity_Zero_CapturesUndoSnapshot()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.UpdateQuantity(productId, 3);

        await _cart.UpdateQuantity(productId, 0);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(productId, snapshot!.ProductId);
        Assert.Equal(3, snapshot.Quantity);
    }



    [Fact]
    public async Task RemoveItem_SecondRemoval_ReplacesSnapshotWithNewestLine()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: firstId));
        await _cart.AddItem(MakeStorefrontProduct(id: secondId));

        await _cart.RemoveItem(firstId);
        await _cart.RemoveItem(secondId);

        var snapshot = _cart.PendingUndo;
        Assert.NotNull(snapshot);
        Assert.Equal(secondId, snapshot!.ProductId);
    }





    [Fact]
    public async Task DismissPendingUndo_GatedOverload_ClearsOnlyTheExpectedOffer()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: firstId));
        await _cart.AddItem(MakeStorefrontProduct(id: secondId));

        await _cart.RemoveItem(firstId);
        var staleOffer = _cart.PendingUndo;
        await _cart.RemoveItem(secondId);
        var currentOffer = _cart.PendingUndo;

        Assert.NotNull(staleOffer);
        Assert.NotNull(currentOffer);
        Assert.NotSame(staleOffer, currentOffer);


        _cart.DismissPendingUndo(staleOffer);
        Assert.Same(currentOffer, _cart.PendingUndo);


        _cart.DismissPendingUndo(currentOffer);
        Assert.Null(_cart.PendingUndo);
    }




    [Fact]
    public async Task UndoRemoveAsync_RestoresPreviousQuantityAndUnit_AndClearsOffer()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, unitType: "Weight");
        await _cart.AddItem(product, 1.5m);
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(1.5m, line.Quantity);
        Assert.Equal(CartItem.UnitTypeWeight, line.UnitType);
        Assert.Null(_cart.PendingUndo);


        var lastRequest = _syncRequests[^1];
        Assert.Single(lastRequest.Items);
        Assert.Equal(productId, lastRequest.Items[0].ProductId);
        Assert.Equal(1.5m, lastRequest.Items[0].Quantity);



    }




    [Fact]
    public async Task UndoRemoveAsync_CatalogResolvesProduct_RestoresWithFreshPriceAndStock()
    {
        var productId = Guid.NewGuid();
        var removed = MakeStorefrontProduct(id: productId, price: 10m, taxRate: 0.21m, stock: 100);
        await _cart.AddItem(removed, 2);
        await _cart.RemoveItem(productId);


        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(
                MakeStorefrontProduct(id: productId, price: 12m, taxRate: 0.10m, stock: 50), false, false, null, false));

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(12m, line.UnitPrice);
        Assert.Equal(0.10m, line.TaxRate);
        Assert.Equal(50, line.Stock);




        _mockStorefrontService.Verify(
            s => s.GetStorefrontProductAsync(productId, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
    }




    [Fact]
    public async Task UndoRemoveAsync_RestoresLineImmediately_BeforeRepriceLookupCompletes()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId, price: 10m), 2);
        await _cart.RemoveItem(productId);

        var lookupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => lookupGate.Task.ContinueWith(
                _ => new QueryResult<StorefrontProductDto>(
                    MakeStorefrontProduct(id: productId, price: 14m, stock: 40), false, false, null, false),
                TaskScheduler.Default));

        var undoTask = _cart.UndoRemoveAsync();


        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(10m, line.UnitPrice);
        Assert.Null(_cart.PendingUndo);

        lookupGate.SetResult();
        await undoTask;

        line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(14m, line.UnitPrice);
        Assert.Equal(40, line.Stock);
    }




    [Fact]
    public async Task RemoveItem_RemovesLineImmediately_BeforeServerSyncCompletes()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId), 2);

        ArmSyncGate();
        var notifications = 0;
        Action onCartChange = () => notifications++;
        _cart.OnChange += onCartChange;

        var removeTask = _cart.RemoveItem(productId);


        await _syncStarted.Task;
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
        Assert.NotNull(_cart.PendingUndo);
        Assert.True(notifications >= 1);

        _syncGate!.SetResult();
        await removeTask;
        _cart.OnChange -= onCartChange;
    }



    [Fact]
    public async Task UndoRemoveAsync_RepriceUnchanged_DoesNotNotifyAgain()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, price: 10m, stock: 100);
        await _cart.AddItem(product, 2);
        await _cart.RemoveItem(productId);
        ArmSyncGate();

        var lookupGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _mockStorefrontService
            .Setup(s => s.GetStorefrontProductAsync(productId, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(() => lookupGate.Task.ContinueWith(
                _ => new QueryResult<StorefrontProductDto>(
                    MakeStorefrontProduct(id: productId, price: 10m, stock: 100), false, false, null, false),
                TaskScheduler.Default));

        var undoTask = _cart.UndoRemoveAsync();



        await WaitUntilAsync(() => _cart.PendingUndo is null);




        var notifications = 0;
        Action onCartChange = () => notifications++;
        _cart.OnChange += onCartChange;
        lookupGate.SetResult();
        await _syncStarted.Task;
        _cart.OnChange -= onCartChange;

        Assert.Equal(0, notifications);
        _syncGate!.SetResult();
        await undoTask;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(5);
        Assert.True(condition(), "Condition not met within the wait window.");
    }






    [Fact]
    public async Task UndoRemoveAsync_ServerRejectsStock_SurfacesLineErrorWithAvailableQuantity()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId, stock: 5);
        await _cart.AddItem(product, 4);
        await _cart.RemoveItem(productId);

        InstallQueuedUpsertHandler();
        EnqueueUpsertFailure(StockRejectionProblemDetailsError(availableQuantity: 2));

        await _cart.UndoRemoveAsync();



        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(4, line.Quantity);
        Assert.True(_cart.LineErrors.TryGetValue(productId, out var error));
        Assert.Equal("insufficient-stock", error.Code);
        Assert.Equal(2, error.ServerQuantity);
    }



    [Fact]
    public async Task AddItem_AfterRemoval_ClearsPendingUndo()
    {
        var removedId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedId));
        await _cart.RemoveItem(removedId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));

        Assert.Null(_cart.PendingUndo);
    }


    [Fact]
    public async Task UpdateQuantity_AfterRemoval_ClearsPendingUndo()
    {
        var removedId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: removedId));
        await _cart.AddItem(MakeStorefrontProduct(id: otherId));
        await _cart.RemoveItem(removedId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.UpdateQuantity(otherId, 7);

        Assert.Null(_cart.PendingUndo);
    }



    [Fact]
    public async Task ClearCart_ClearsPendingUndo()
    {
        var productId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId));
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.ClearCart();

        Assert.Null(_cart.PendingUndo);
    }


    [Fact]
    public async Task UndoRemoveAsync_Twice_SecondCallIsNoOp()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.RemoveItem(productId);

        await _cart.UndoRemoveAsync();
        await _cart.UndoRemoveAsync();


        Assert.Single(_cart.Items);
        Assert.Equal(1, _cart.Items.Single(i => i.ProductId == productId).Quantity);
    }



    [Fact]
    public async Task DismissPendingUndo_ClearsOfferAndKeepsLineRemoved()
    {
        var productId = Guid.NewGuid();
        var product = MakeStorefrontProduct(id: productId);
        await _cart.AddItem(product);
        await _cart.RemoveItem(productId);
        Assert.NotNull(_cart.PendingUndo);

        _cart.DismissPendingUndo();

        Assert.Null(_cart.PendingUndo);
        Assert.DoesNotContain(_cart.Items, i => i.ProductId == productId);
    }






    [Fact]
    public async Task UndoRemoveAsync_ProductAlreadyBackInCart_MergesQuantity()
    {
        var productId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId), 2);
        await _cart.AddItem(MakeStorefrontProduct(id: otherId));
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);



        var adoptedCart = new PublicCartDto
        {
            Id = Guid.NewGuid(),
            Items =
            [
                new EcommerceCartItemDto { ProductId = productId, ProductName = "Back", Quantity = 1 },
                new EcommerceCartItemDto { ProductId = otherId, ProductName = "Other", Quantity = 1 }
            ]
        };
        EnqueueUpsertConflict();
        EnqueueUpsertConflict();
        SetupServerCartReads(new PublicCartDto { Id = _serverCart.Id }, adoptedCart);
        InstallQueuedUpsertHandler();

        await _cart.RemoveItem(productId);
        Assert.Single(_cart.Items, i => i.ProductId == productId);
        Assert.NotNull(_cart.PendingUndo);

        await _cart.UndoRemoveAsync();

        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(3, line.Quantity);
        Assert.Null(_cart.PendingUndo);
    }




    [Fact]
    public async Task UndoRemoveAsync_WhileSyncInFlight_WaitsForMutationGate()
    {
        var productId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        await _cart.AddItem(MakeStorefrontProduct(id: productId));
        await _cart.AddItem(MakeStorefrontProduct(id: otherId));
        Assert.Equal(_serverCart.Id, _cart.CurrentCartId);

        ArmSyncGate();


        var removal = _cart.RemoveItem(productId);
        await _syncStarted.Task;
        Assert.False(removal.IsCompleted);



        var undo = _cart.UndoRemoveAsync();
        Assert.False(undo.IsCompleted);

        _syncGate!.SetResult();
        await Task.WhenAll(removal, undo);



        var line = _cart.Items.Single(i => i.ProductId == productId);
        Assert.Equal(1, line.Quantity);
        Assert.Null(_cart.PendingUndo);
        Assert.Equal(4, _syncRequests.Count);
    }
}
