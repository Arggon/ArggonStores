using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart add-feedback and sync-status (OpenSpec add-storefront-cart-add-
/// feedback-and-sync-status, tasks 4.1-4.4): the success toast renders through the
/// toast host (real <see cref="ToastService"/> registered in DI) after a unit add and
/// a weight-modal confirm, rapid successive adds keep a single active toast while the
/// sequence remounts it, the live-region announcement is kept (and cleared on
/// dismissal), and the "Guardando…" sync indicator tracks <c>IsSyncing</c>.
/// </summary>
public class StorefrontCartAddFeedbackTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private bool _isSyncing;
    private CartLineError? _cartError;
    private readonly ToastService _toastService = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public StorefrontCartAddFeedbackTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.CartError).Returns(() => _cartError);
        _cartState.Setup(c => c.IsSyncing).Returns(() => _isSyncing);
        _cartState.Setup(c => c.GetSubTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity));
        _cartState.Setup(c => c.GetTaxTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.GetTotal()).Returns(() =>
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity) +
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>()))
            .Callback<StorefrontProductDto>(p =>
            {
                var step = CartItem.QuantityStepFor(p.UnitType);
                var existing = _trackedItems.FirstOrDefault(i => i.ProductId == p.Id);
                if (existing is not null)
                    existing.Quantity += step;
                else
                    _trackedItems.Add(new CartItem
                    {
                        ProductId = p.Id,
                        ProductName = p.Name,
                        UnitPrice = p.Price,
                        TaxRate = p.TaxRate,
                        Quantity = step,
                        UnitType = p.UnitType
                    });
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);
        // OpenSpec add-storefront-additem-quantity-overload: weight-modal confirm goes
        // through the exact-quantity overload; mirror the cart merge so the toast and
        // badge render.
        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()))
            .Callback<StorefrontProductDto, decimal>((p, quantity) =>
            {
                var existing = _trackedItems.FirstOrDefault(i => i.ProductId == p.Id);
                if (existing is not null)
                    existing.Quantity += quantity;
                else
                    _trackedItems.Add(new CartItem
                    {
                        ProductId = p.Id,
                        ProductName = p.Name,
                        UnitPrice = p.Price,
                        TaxRate = p.TaxRate,
                        Quantity = quantity,
                        UnitType = p.UnitType
                    });
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton(Mock.Of<IAddressService>());
        // Task 4.x: the REAL toast service so the host actually renders Toast.razor
        // from IToastService state (mocks would swallow every Show).
        Services.AddSingleton<IToastService>(_toastService);
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    private static StorefrontProductDto MakeProduct(Guid? id = null, string name = "Manzanas", decimal price = 2.5m,
        string unitType = "Unit", decimal availableStock = 50)
    {
        return new StorefrontProductDto
        {
            Id = id ?? Guid.NewGuid(),
            Name = name,
            Barcode = "123456",
            Price = price,
            TaxRate = 0.13m,
            UnitType = unitType,
            CategoryName = "Frutas",
            InStock = true,
            AvailableStock = availableStock,
        };
    }

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = products.Length,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    private IRenderedComponent<Storefront> RenderWithProducts(params StorefrontProductDto[] products)
    {
        SetupProducts(products);
        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains(products[0].Name, cut.Markup));
        return cut;
    }

    private void AddProduct(IRenderedComponent<Storefront> cut, StorefrontProductDto product)
        => cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

    // ── 4.1 — unit add shows the success toast, live region kept ──

    [Fact]
    public void UnitAdd_ShowsSuccessToast_AndKeepsLiveRegionAnnouncement()
    {
        var product = MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
        });

        // The pre-existing live region announcement is preserved.
        var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
        Assert.Contains("Producto agregado al carrito", status.TextContent);

        // And the cart badge still updated (no regression in the add flow).
        cut.WaitForAssertion(() => Assert.Contains("1", cut.Find("aside").TextContent));
    }

    // ── 4.2 — weight modal confirm shows the success toast ──

    [Fact]
    public void WeightModalConfirm_ShowsSuccessToast()
    {
        var product = MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.Find("#storefront-weight-input").Change("1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
            Assert.Contains("Manzanas", cut.Find("aside").TextContent);
        });
    }

    // ── 4.3 — rapid successive adds: single-active toast, sequence remount ──

    [Fact]
    public void RapidSuccessiveAdds_SingleActiveToast_SequenceChanges_NoDuplicateAnnouncement()
    {
        var product = MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));
        var firstSequence = _toastService.Current!.Sequence;

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            // Replacement happened with a new sequence (host remounts Toast.razor via @key).
            Assert.True(_toastService.Current!.Sequence > firstSequence);

            // Exactly ONE toast is rendered — no duplicates.
            Assert.Single(cut.FindAll("[data-testid='toast-host'] div[role='alert']"));

            // The live region keeps exactly one announcement span.
            Assert.Single(cut.FindAll("[data-testid='cart-live-region'] span[role='status']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.Contains("Producto agregado al carrito", status.TextContent);
        });
    }

    [Fact]
    public void ToastDismissed_ToastGone_AndLiveRegionCleared()
    {
        var product = MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));

        // The toast SERVICE owns dismissal (design D2); the host clears the live region.
        _toastService.Dismiss();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='alert']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.Equal(string.Empty, status.TextContent);
        });
    }

    // ── 4.4 — sync indicator driven by IsSyncing ──

    [Fact]
    public void SyncInProgress_IndicatorVisible_IdleAgain_IndicatorGone()
    {
        var product = MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        // In-flight upsert: the indicator appears with polite status semantics.
        _isSyncing = true;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var indicator = cut.Find("[data-testid='cart-sync-indicator']");
            Assert.Equal("status", indicator.GetAttribute("role"));
            Assert.Contains("Guardando", indicator.TextContent);
        });

        // Sync completes: the indicator disappears.
        _isSyncing = false;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
            Assert.Empty(cut.FindAll("[data-testid='cart-sync-indicator']")));
    }

    // ── 4.5 (page half) — failure banner still renders while NOT syncing ──

    [Fact]
    public void SyncFailed_BannerVisible_IndicatorHidden()
    {
        var product = MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        _cartError = new CartLineError(
            Code: "cart-sync-failed",
            DisplayMessage: "No pudimos guardar tu carrito. Inténtalo de nuevo.",
            ServerQuantity: null);
        _isSyncing = false;
        _cartState.Raise(c => c.OnChange += null);

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[data-testid='cart-level-error']");
            Assert.Contains("No pudimos guardar tu carrito", banner.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='cart-sync-indicator']"));
        });
    }
}
