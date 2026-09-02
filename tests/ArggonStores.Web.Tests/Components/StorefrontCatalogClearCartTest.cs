using System.Reflection;
using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop.Infrastructure;

namespace ArggonStores.Web.Tests.Components;

// Regression test for the OpenSpec 227 task-6.1 sweep: StorefrontCatalog.ClearCart used to
// discard the gated ClearCart task and call ClearServerCartId immediately, so the gated
// sync later ran with a null cart identity and never deleted the server-side cart (orphan).
// Awaiting ClearCart before clearing the id deletes the server cart while its identity is
// still known. Uses the REAL StorefrontCartState so the delete is actually observed.
// Shares the static LocalStorage module cache with CartStateTest — must not run in parallel with it.
[Collection("LocalStorage")]
public class StorefrontCatalogClearCartTest : BunitContext
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly StorefrontCartState _cartState;

    public StorefrontCatalogClearCartTest()
    {
        ResetLocalStorageModule();

        var module = new Mock<IJSObjectReference>();
        module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
        module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());
        module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("removeItem", It.IsAny<object?[]?>()))
            .Returns((string methodName, object?[]? args) => HandleRemoveItem());

        _jsRuntime = new Mock<IJSInProcessRuntime>();
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()))
            .ReturnsAsync(module.Object);

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = new List<StorefrontProductDto>(),
                    TotalCount = 0,
                }, false, false, null, false));

        _cartState = new StorefrontCartState(_jsRuntime.Object, _storefrontService.Object);

        Services.AddSingleton<IStorefrontCartState>(_cartState);
        Services.AddSingleton<IStorefrontService>(_storefrontService.Object);
        Services.AddSingleton<IJSRuntime>(_jsRuntime.Object);
    }

    // Concurrency seam (same pattern as StorefrontCartStateTest): when armed, the FIRST
    // removeItem write does not complete until the test releases the TCS, reproducing the
    // real-world window where a discarded ClearCart is parked mid-mutation on storage I/O.
    private TaskCompletionSource? _removeItemGate;
    private bool _removeItemGateConsumed;

    private void ArmRemoveItemGate()
    {
        _removeItemGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _removeItemGateConsumed = false;
    }

    private ValueTask<IJSVoidResult> HandleRemoveItem()
    {
        if (_removeItemGate is { Task.IsCompleted: false } && !_removeItemGateConsumed)
        {
            _removeItemGateConsumed = true;
            var gate = _removeItemGate;
            return new ValueTask<IJSVoidResult>(
                gate.Task.ContinueWith<IJSVoidResult>(_ => Mock.Of<IJSVoidResult>(), TaskScheduler.Default));
        }

        return new ValueTask<IJSVoidResult>();
    }

    [Fact]
    public async Task ClearCart_DeletesServerCartWhileIdentityIsKnown_ThenClearsCartId()
    {
        var productId = Guid.NewGuid();
        var cartId = Guid.NewGuid();
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = cartId });

        var cut = Render<StorefrontCatalog>(p => p.Add(c => c.Subdomain, "test-store"));
        _cartState.SetSubdomain("test-store");

        await _cartState.AddItem(new StorefrontProductDto
        {
            Id = productId,
            Name = "Test Product",
            Barcode = "123456",
            UnitType = "Unit",
            Price = 10m,
            TaxRate = 0m,
            AvailableStock = 10m,
            InStock = true,
        });
        Assert.Equal(cartId, _cartState.CurrentCartId);

        await cut.Instance.ClearCart();

        // The server cart must be deleted during the awaited ClearCart (identity known),
        // and only afterwards is the local identity cleared.
        _storefrontService.Verify(
            s => s.DeleteCartAsync(cartId, "test-store", It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Null(_cartState.CurrentCartId);
    }

    [Fact]
    public async Task OldFireAndForgetPattern_OrphansServerCart_Documentation()
    {
        // Documents the bug mechanism the awaited fix addresses: discarding the gated
        // ClearCart and clearing the identity synchronously (the old implementation body)
        // makes the later sync see no identity and skip DeleteCartAsync entirely — the
        // server-side cart is orphaned while the UI believes the cart was reset.
        var productId = Guid.NewGuid();
        var cartId = Guid.NewGuid();
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = cartId });

        Render<StorefrontCatalog>(p => p.Add(c => c.Subdomain, "test-store"));
        _cartState.SetSubdomain("test-store");

        await _cartState.AddItem(new StorefrontProductDto
        {
            Id = productId,
            Name = "Test Product",
            Barcode = "123456",
            UnitType = "Unit",
            Price = 10m,
            TaxRate = 0m,
            AvailableStock = 10m,
            InStock = true,
        });
        Assert.Equal(cartId, _cartState.CurrentCartId);

        // Old implementation body, with the discarded task made observable. The gate seam
        // parks the mutation at its storage write (as real JS interop would), so the
        // synchronous identity clear lands mid-mutation — the exact production race.
        ArmRemoveItemGate();
        var discardedClear = _cartState.ClearCart();
        _cartState.ClearServerCartId();
        _removeItemGate!.SetResult();
        await discardedClear;

        // The sync core found no identity, so the server cart was never deleted: orphan.
        _storefrontService.Verify(
            s => s.DeleteCartAsync(cartId, "test-store", It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Null(_cartState.CurrentCartId);
    }

    private static void ResetLocalStorageModule()
    {
        var field = typeof(LocalStorage).GetField("_module",
            BindingFlags.Static | BindingFlags.NonPublic);
        field?.SetValue(null, null);
    }
}
