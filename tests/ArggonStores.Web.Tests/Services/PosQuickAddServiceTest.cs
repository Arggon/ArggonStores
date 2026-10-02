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
    private readonly PosQuickAddService _service;

    public PosQuickAddServiceTest()
    {
        _productService = new Mock<IProductService>();
        _cartState = new Mock<ICartState>();
        _service = new PosQuickAddService(
            _productService.Object,
            _cartState.Object,
            NullLogger<PosQuickAddService>.Instance);
    }

    // Legacy local pinned IVA 21% and stock 100 — every call site passes them
    // explicitly against the shared fixture (task-issue-36).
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

    // Regression (bug-pos-quick-add-bypasses-stock-gate): the hotkeys carry no local
    // stock check, so the cart's own gate is what refuses an out-of-stock add — and
    // the refusal must reach the POS page as a notice instead of vanishing, which is
    // what made the add silent before.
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

    // The quick-add path needs no up-front snapshot wiring of its own
    // (task-snapshot-refresh-upfront-paths): it funnels into AddItem, whose refusal
    // refreshes the stale snapshot inside the cart state. Pinned end to end through
    // the REAL PosCartState (crafted stale-high line, seeded via the same reflection
    // seam PosCartStateStockGateTest uses), so a regression that moved the gate out
    // of AddItem would fail here too.
    [Fact]
    public async Task AddByIndexAsync_RefusedThroughRealCart_RefreshesStaleSnapshot()
    {
        var localStorage = new FakeLocalStorageModule();
        var jsRuntime = new Mock<IJSInProcessRuntime>(MockBehavior.Strict);
        jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(localStorage.Object);
        var fakeTime = new FakeTimeProvider();
        var cart = new PosCartState(new LocalStorage(jsRuntime.Object), NullLogger<PosCartState>.Instance, fakeTime);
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
        var realCartService = new PosQuickAddService(_productService.Object, cart, NullLogger<PosQuickAddService>.Instance);
        SetupTopSelling(product);
        var raised = 0;
        realCartService.OutOfStockRefused += () => raised++;

        await realCartService.AddByIndexAsync(1);

        Assert.Equal(1, raised);
        var line = Assert.Single(cart.Items);
        Assert.Equal(5, line.Quantity); // the refusal never mutates the quantity
        Assert.Equal(2m, line.Stock);   // but the stale-high snapshot converged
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

    // An index the shortcut cannot map, and a fetch that never produced a product,
    // are not refusals: no notice for an action that never reached the cart.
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

    // A throwing listener must not escape into the keyboard-shortcut dispatch: the
    // spec invariant (pos-quick-add-078) is that no failure reaches the renderer.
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
