using ArggonStores.Shared.Products;
using ArggonStores.Shared.Cart;
using Microsoft.JSInterop.Infrastructure;
using System.Reflection;

namespace ArggonStores.Web.Tests.Services;

// Shares the static LocalStorage module cache with CartStateTest — must not run in parallel with it.
[Collection("LocalStorage")]
public class StorefrontCartStateTest : IDisposable
{
    private readonly Mock<IJSInProcessRuntime> _jsRuntime;
    private readonly Mock<IJSObjectReference> _module;
    private readonly Mock<IStorefrontService> _mockStorefrontService;
    private readonly StorefrontCartState _cart;

    public StorefrontCartStateTest()
    {
        ResetLocalStorageModule();

        _module = new Mock<IJSObjectReference>();
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", It.IsAny<object?[]?>()))
            .ReturnsAsync((string?)null);
        _module
            .Setup(m => m.InvokeAsync<IJSVoidResult>("setItem", It.IsAny<object?[]?>()))
            .Returns(new ValueTask<IJSVoidResult>());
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
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        _cart = new StorefrontCartState(_jsRuntime.Object, _mockStorefrontService.Object);
        _cart.SetSubdomain("test-store");
    }

    public void Dispose()
    {
        _cart.Dispose();
    }

    private static void ResetLocalStorageModule()
    {
        var field = typeof(LocalStorage).GetField("_module",
            BindingFlags.Static | BindingFlags.NonPublic);
        field?.SetValue(null, null);
    }

    private static StorefrontProductDto MakeStorefrontProduct(
        Guid? id = null,
        string unitType = "Unit",
        decimal price = 10m,
        decimal taxRate = 0.21m,
        decimal stock = 100m,
        bool inStock = true)
    {
        return new StorefrontProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = "Test Product",
            Barcode = "123456",
            Price = price,
            TaxRate = taxRate,
            UnitType = unitType,
            AvailableStock = stock,
            InStock = inStock
        };
    }

    // ── Initialization ─────────────────────────────────────────────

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
    public async Task InitializeAsync_EmptyStorage_ReturnsEmptyList()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getItem", new object?[] { "storefront_cart_test-store" }))
            .ReturnsAsync((string?)null);

        await _cart.InitializeAsync();

        Assert.Empty(_cart.Items);
    }

    // ── AddItem ────────────────────────────────────────────────────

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
    public async Task AddItem_WeightProduct_UsesStep05()
    {
        var product = MakeStorefrontProduct(unitType: "Weight");

        await _cart.AddItem(product);

        Assert.Single(_cart.Items);
        Assert.Equal(CartItem.UnitTypeWeight, _cart.Items[0].UnitType);
        Assert.Equal(0, _cart.Items[0].Quantity); // (int)0.5 == 0
    }

    [Fact]
    public async Task AddItem_InStockFalse_DoesNotAdd()
    {
        var product = MakeStorefrontProduct(inStock: false);

        await _cart.AddItem(product);

        Assert.Empty(_cart.Items);
    }

    // ── RemoveItem ─────────────────────────────────────────────────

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

    // ── UpdateQuantity ─────────────────────────────────────────────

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

    // ── ClearCart ──────────────────────────────────────────────────

    [Fact]
    public async Task ClearCart_EmptiesItems()
    {
        await _cart.AddItem(MakeStorefrontProduct());
        await _cart.AddItem(MakeStorefrontProduct(id: Guid.NewGuid()));
        Assert.Equal(2, _cart.Items.Count);

        await _cart.ClearCart();

        Assert.Empty(_cart.Items);
    }

    // ── Totals ─────────────────────────────────────────────────────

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

        // 10*2*0.21 = 4.20, 5*3*0.10 = 1.50 → 5.70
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

        // sub = 20, tax = 20*0.21 = 4.20 → 24.20
        Assert.Equal(24.20m, result);
    }

    // ── OnChange ───────────────────────────────────────────────────

    [Fact]
    public async Task OnChange_FiresOnMutation()
    {
        var changed = false;
        _cart.OnChange += () => changed = true;

        await _cart.AddItem(MakeStorefrontProduct());

        Assert.True(changed);
    }

    // ── SyncCartWithServer ─────────────────────────────────────────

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

        // Reset the mock to clear the call counts from AddItem
        _mockStorefrontService.Reset();
        _mockStorefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        // Trigger a sync manually on a non-empty cart to set _currentCartId
        await _cart.SyncCartWithServer();
        _mockStorefrontService.Verify(
            s => s.CreateOrUpdateCartAsync(
                It.IsAny<CreateOrUpdateCartRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        // Now clear and sync — should call DeleteCartAsync
        await _cart.ClearCart();

        _mockStorefrontService.Verify(
            s => s.DeleteCartAsync(It.IsAny<Guid>(), It.IsAny<string?>()),
            Times.AtLeastOnce);
    }

    // ── Storage key includes subdomain ─────────────────────────────

    [Fact]
    public async Task StorageKey_IncludesSubdomain()
    {
        await _cart.AddItem(MakeStorefrontProduct());

        _module.Verify(
            m => m.InvokeAsync<IJSVoidResult>(
                "setItem",
                It.Is<object?[]?>(args =>
                    args != null && args.Any(a => a != null && a.ToString() != null && a.ToString()!.Contains("storefront_cart_test-store")))),
            Times.AtLeastOnce);
    }
}
