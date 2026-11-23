using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop.Infrastructure;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Services;

public class PosQuickAddServiceTest
{
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICartState> _cartState;
    private readonly Mock<IAuthState> _authState;
    private readonly Mock<IStockVersionService> _stockVersionService;
    private readonly PosQuickAddService _service;




    private string _stockVersion = "v1";

    public PosQuickAddServiceTest()
    {
        _productService = new Mock<IProductService>();
        _cartState = new Mock<ICartState>();
        _authState = new Mock<IAuthState>();
        _stockVersionService = new Mock<IStockVersionService>();
        _stockVersionService
            .Setup(s => s.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _stockVersion);
        _service = new PosQuickAddService(
            _productService.Object,
            _cartState.Object,
            _authState.Object,
            _stockVersionService.Object,
            NullLogger<PosQuickAddService>.Instance);
    }



    private static ProductDto MakeProduct(string unitType = "Unit")
        => CatalogTestFixtures.MakeProduct(unitType: unitType, taxRate: 0.21m, stock: 100m);
    private void SetupTopSelling(params ProductDto[] products)
    {
        _productService
            .Setup(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(products.ToList(), false, false, null, false));
    }

    [Fact]
    public async Task AddByIndexAsync_UnitProduct_AddsWithQuantityOne()
    {
        var product = MakeProduct();
        SetupTopSelling(product);

        await _service.AddByIndexAsync(1);

        _cartState.Verify(c => c.AddItem(product, null, 1), Times.Once);
    }

    [Fact]
    public async Task AddByIndexAsync_ResolvesPositionalIndex()
    {
        var first = MakeProduct();
        var second = MakeProduct();
        var third = MakeProduct();
        SetupTopSelling(first, second, third);

        await _service.AddByIndexAsync(3);

        _cartState.Verify(c => c.AddItem(third, null, 1), Times.Once);
    }

    [Fact]
    public async Task AddByIndexAsync_WeightProduct_AddsWithWeight()
    {
        var product = MakeProduct(unitType: "Weight");
        SetupTopSelling(product);

        await _service.AddByIndexAsync(1);

        _cartState.Verify(c => c.AddItem(product, 1m, It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task AddByIndexAsync_IndexBelowOne_CartUntouched()
    {
        SetupTopSelling(MakeProduct());

        await _service.AddByIndexAsync(0);

        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);
        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddByIndexAsync_IndexAboveNine_CartUntouched()
    {
        SetupTopSelling(MakeProduct());

        await _service.AddByIndexAsync(10);

        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);
        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddByIndexAsync_IndexBeyondAvailableProducts_CartUntouched()
    {
        SetupTopSelling(MakeProduct());

        await _service.AddByIndexAsync(2);

        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task AddByIndexAsync_FetchFailure_CartUntouchedAndNoThrow()
    {
        _productService
            .Setup(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var exception = await Record.ExceptionAsync(() => _service.AddByIndexAsync(1));

        Assert.Null(exception);
        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);
    }





    [Fact]
    public async Task AddByIndexAsync_CartRefusesOutOfStock_RaisesOutOfStockRefused()
    {
        var product = MakeProduct();
        SetupTopSelling(product);
        var raised = 0;
        _service.OutOfStockRefused += () => raised++;
        _cartState
            .Setup(c => c.AddItem(product, null, 1))
            .ReturnsAsync(CartAddOutcome.OutOfStock);

        await _service.AddByIndexAsync(1);

        Assert.Equal(1, raised);
    }







    [Fact]
    public async Task AddByIndexAsync_RefusedThroughRealCart_RefreshesStaleSnapshot()
    {
        var localStorage = new FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var fakeTime = new FakeTimeProvider();
        var cart = new PosCartState(new LocalStorage(jsRuntime.Object), NullLogger<PosCartState>.Instance, new TestFeatureFlags(), fakeTime);
        var product = CatalogTestFixtures.MakeProduct(stock: 2m, taxRate: 0.21m);
        typeof(CartStateBase<CartItem>)
            .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(cart, new List<CartItem>
            {
                new()
                {
                    ProductId = product.Id, ProductName = product.Name, UnitType = CartItem.UnitTypeUnit,
                    UnitPrice = product.Price, Quantity = 5, Stock = 185m, LineTotal = 50m, TaxRate = 0.21m
                }
            });
        var realCartService = new PosQuickAddService(_productService.Object, cart, _authState.Object, _stockVersionService.Object, NullLogger<PosQuickAddService>.Instance);
        SetupTopSelling(product);
        var raised = 0;
        realCartService.OutOfStockRefused += () => raised++;

        await realCartService.AddByIndexAsync(1);

        Assert.Equal(1, raised);
        var line = Assert.Single(cart.Items);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(2m, line.Stock);
        Assert.Equal(5m, cart.GetStockCap(line));
    }

    [Fact]
    public async Task AddByIndexAsync_AcceptedAdd_RaisesNoOutOfStockRefused()
    {
        var product = MakeProduct();
        SetupTopSelling(product);
        var raised = 0;
        _service.OutOfStockRefused += () => raised++;
        _cartState
            .Setup(c => c.AddItem(product, null, 1))
            .ReturnsAsync(CartAddOutcome.Added);

        await _service.AddByIndexAsync(1);

        Assert.Equal(0, raised);
    }



    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task AddByIndexAsync_IndexOutsideRange_RaisesNoOutOfStockRefused(int index)
    {
        SetupTopSelling(MakeProduct());
        var raised = 0;
        _service.OutOfStockRefused += () => raised++;

        await _service.AddByIndexAsync(index);

        Assert.Equal(0, raised);
    }



    [Fact]
    public async Task AddByIndexAsync_ThrowingListener_DoesNotEscape()
    {
        var product = MakeProduct();
        SetupTopSelling(product);
        _service.OutOfStockRefused += () => throw new InvalidOperationException("listener fault");
        _cartState
            .Setup(c => c.AddItem(product, null, 1))
            .ReturnsAsync(CartAddOutcome.OutOfStock);

        var exception = await Record.ExceptionAsync(() => _service.AddByIndexAsync(1));

        Assert.Null(exception);
    }

    [Fact]
    public async Task AddByIndexAsync_TwoConsecutiveAdds_FetchesTopSellingOnlyOnce()
    {
        var first = MakeProduct();
        var second = MakeProduct();
        SetupTopSelling(first, second);

        await _service.AddByIndexAsync(1);
        await _service.AddByIndexAsync(2);

        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(c => c.AddItem(first, null, 1), Times.Once);
        _cartState.Verify(c => c.AddItem(second, null, 1), Times.Once);
    }




    [Fact]
    public async Task AddByIndexAsync_StockVersionChangedAfterSale_RefetchesTopSelling()
    {
        var cachedList = new List<ProductDto> { MakeProduct() };
        var refetchedList = new List<ProductDto> { MakeProduct() };
        _productService
            .SetupSequence(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(cachedList, false, false, null, false))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(refetchedList, false, false, null, false));

        await _service.AddByIndexAsync(1);
        _stockVersion = "v2";
        await _service.AddByIndexAsync(1);

        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        _cartState.Verify(c => c.AddItem(refetchedList[0], null, 1), Times.Once);
    }





    [Fact]
    public async Task AddByIndexAsync_RefetchedList_ReplacesStaleCachedDto()
    {
        var productId = Guid.NewGuid();
        var staleLow = CatalogTestFixtures.MakeProduct(id: productId, stock: 0m, taxRate: 0.21m);
        var replenished = CatalogTestFixtures.MakeProduct(id: productId, stock: 40m, taxRate: 0.21m);
        _productService
            .SetupSequence(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(new List<ProductDto> { staleLow }, false, false, null, false))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(new List<ProductDto> { replenished }, false, false, null, false));

        await _service.AddByIndexAsync(1);
        _cartState.Verify(c => c.AddItem(staleLow, null, 1), Times.Once);

        _stockVersion = "v2";
        await _service.AddByIndexAsync(1);

        _cartState.Verify(c => c.AddItem(staleLow, null, 1), Times.Once);
        _cartState.Verify(c => c.AddItem(replenished, null, 1), Times.Once);
    }




    [Fact]
    public async Task AddByIndexAsync_VersionReadFailsAfterFetch_KeepsCachedListAndDoesNotThrow()
    {
        SetupTopSelling(MakeProduct());
        await _service.AddByIndexAsync(1);
        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Once);

        _stockVersionService
            .Setup(s => s.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("version endpoint down"));

        var exception = await Record.ExceptionAsync(() => _service.AddByIndexAsync(1));

        Assert.Null(exception);
        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Once);
    }




    [Fact]
    public async Task AddByIndexAsync_VersionReadFailsBeforeAnyFetch_StillFetchesList()
    {
        var product = MakeProduct();
        SetupTopSelling(product);
        _stockVersionService
            .Setup(s => s.GetAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("version endpoint down"));

        var exception = await Record.ExceptionAsync(() => _service.AddByIndexAsync(1));

        Assert.Null(exception);
        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(c => c.AddItem(product, null, 1), Times.Once);
    }






    [Fact]
    public async Task AddByIndexAsync_FetchFailure_NextActivationRetries()
    {
        var product = MakeProduct();
        _productService
            .SetupSequence(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(new List<ProductDto> { product }, false, false, null, false));

        await _service.AddByIndexAsync(1);
        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);

        await _service.AddByIndexAsync(1);

        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        _cartState.Verify(c => c.AddItem(product, null, 1), Times.Once);
    }







    [Fact]
    public async Task AddByIndexAsync_ErrorResultNotCachedAsEmpty_NextActivationRetries()
    {
        var product = MakeProduct();
        _productService
            .SetupSequence(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResult<List<ProductDto>>.FromError("top-selling endpoint down"))
            .ReturnsAsync(new QueryResult<List<ProductDto>>(new List<ProductDto> { product }, false, false, null, false));

        await _service.AddByIndexAsync(1);
        _cartState.Verify(c => c.AddItem(It.IsAny<ProductDto>(), It.IsAny<decimal?>(), It.IsAny<int>()), Times.Never);

        await _service.AddByIndexAsync(1);

        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        _cartState.Verify(c => c.AddItem(product, null, 1), Times.Once);
    }

    [Fact]
    public async Task AddByIndexAsync_ConcurrentTriggers_ShareSingleFetch()
    {
        var gate = new TaskCompletionSource();
        var products = new List<ProductDto> { MakeProduct() };
        _productService
            .Setup(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await gate.Task;
                return new QueryResult<List<ProductDto>>(products, false, false, null, false);
            });

        var firstCall = _service.AddByIndexAsync(1);
        var secondCall = _service.AddByIndexAsync(1);
        gate.SetResult();
        await Task.WhenAll(firstCall, secondCall);

        _productService.Verify(p => p.GetTopSellingAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cartState.Verify(c => c.AddItem(products[0], null, 1), Times.Exactly(2));
    }

    [Fact]
    public async Task SelectPreviousAsync_DelegatesToCartState()
    {
        await _service.SelectPreviousAsync();

        _cartState.Verify(c => c.SelectPrevious(), Times.Once);
    }

    [Fact]
    public async Task SelectNextAsync_DelegatesToCartState()
    {
        await _service.SelectNextAsync();

        _cartState.Verify(c => c.SelectNext(), Times.Once);
    }

    [Fact]
    public async Task RemoveSelectedAsync_DelegatesToCartState()
    {
        await _service.RemoveSelectedAsync();

        _cartState.Verify(c => c.RemoveSelected(), Times.Once);
    }
}
