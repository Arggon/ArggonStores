using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront cart add-feedback and sync-status (OpenSpec add-storefront-cart-add-
/// feedback-and-sync-status, tasks 4.1-4.4; a11y split per update-toast-a11y-and-
/// cleanup): the success toast renders through the toast host (real <see
/// cref="ToastService"/> registered in DI) after a unit add and a weight-modal
/// confirm, rapid successive adds keep a single active toast while the sequence
/// remounts it, the visible toast is the single live-channel announcer (status
/// semantics) while the persistent cart live region keeps announcing cart state
/// only (item count — never the toast text), and the "Guardando…" sync indicator
/// tracks <c>IsSyncing</c>.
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
                var step = CartItem.QuantityGridFor(p.UnitType);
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
            .Returns(Task.FromResult(CartAddOutcome.Added));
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
            .Returns(Task.FromResult(CartAddOutcome.Added));

        // Task 4.x: the REAL toast service so the host actually renders Toast.razor
        // from IToastService state (mocks would swallow every Show).
        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object,
            cartState: _cartState.Object, toastService: _toastService);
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

    // ── 4.1 — unit add shows the success toast; live region announces cart state ──

    [Fact]
    public void UnitAdd_ShowsSuccessToast_LiveRegionAnnouncesCartCountNotToastText()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='status']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
        });

        // The live region announces the cart state (new count) and never mirrors
        // the toast text while the toast is visible (update-toast-a11y-and-cleanup).
        var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
        Assert.Contains("Carrito: 1 artículo.", status.TextContent);
        Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);

        // And the cart badge still updated (no regression in the add flow).
        cut.WaitForAssertion(() => Assert.Contains("1", cut.Find("aside").TextContent));
    }

    // ── 4.2 — weight modal confirm shows the success toast ──

    [Fact]
    public void WeightModalConfirm_ShowsSuccessToast()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
        {
            var toast = cut.Find("[data-testid='toast-host'] div[role='status']");
            Assert.Contains("Producto agregado al carrito", toast.TextContent);
            Assert.Contains("Manzanas", cut.Find("aside").TextContent);
        });
    }

    // ── 4.3 — rapid successive adds: single-active toast, sequence remount ──

    [Fact]
    public void RapidSuccessiveAdds_SingleActiveToast_SequenceChanges_NoDuplicateAnnouncement()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));
        var firstSequence = _toastService.Current!.Sequence;

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            // Replacement happened with a new sequence (host remounts Toast.razor via @key).
            Assert.True(_toastService.Current!.Sequence > firstSequence);

            // Exactly ONE toast is rendered — no duplicates (polite status semantics).
            Assert.Single(cut.FindAll("[data-testid='toast-host'] div[role='status']"));

            // The live region keeps exactly one announcement span, carrying the cart
            // count (state) — never the toast text. The mock merges the second add
            // into the same line, so the line count (and announcement) is unchanged.
            Assert.Single(cut.FindAll("[data-testid='cart-live-region'] span[role='status']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.Contains("Carrito: 1 artículo.", status.TextContent);
            Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);
        });
    }

    [Fact]
    public void ToastDismissed_ToastGone_LiveRegionDoesNotRepeatToastText()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.Contains("Producto agregado al carrito", cut.Markup));

        // The toast SERVICE owns dismissal (design D2); the live region keeps its
        // last cart-state announcement and never repeats the toast text.
        _toastService.Dismiss();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));
            var status = cut.Find("[data-testid='cart-live-region'] span[role='status']");
            Assert.DoesNotContain("Producto agregado al carrito", status.TextContent);
        });
    }

    // ── 4.4 — sync indicator driven by IsSyncing ──

    [Fact]
    public void SyncInProgress_IndicatorVisible_IdleAgain_IndicatorGone()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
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
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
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

    // ── Stock-gate refusal surfacing (bug-storefront-cart-additem-has-no-stock-gate,
    // task-cart-optimistic-toast-on-rejected-add) ──
    // The catalog decides the feedback BEFORE any toast, from the same client-side
    // inputs the state's gate reads, so a refused add shows exactly one error toast
    // (assertive, spec-113's error semantics) and the success toast never fires at
    // all; the gate's own typed outcome stays the authority and corrects the toast
    // if it ever disagrees with the pre-commit read.

    [Fact]
    public void UnitAdd_RefusedByReservedStock_ShowsExactlyOneErrorToast_NeverSuccess()
    {
        // The reachable refusal (the QA hunt's 4th-"Bagels" add): the product is
        // InStock so the card offers Agregar, but the cart already reserves its
        // whole stock. The pre-filled line lets the pre-commit check see the
        // refusal before any toast; the mock mirrors the state's typed refusal
        // without mutating.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", availableStock: 4);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = product.AvailableStock,
            UnitType = product.UnitType
        });
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            // Assertive alert semantics for the refusal — and no success toast anywhere.
            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));

            // The pin that outlives the flash bug: Sequence counts Show calls on the
            // toast service, so 1 means the success toast never fired for this
            // refused add — the old optimistic-show-then-replace flow would read 2.
            Assert.Equal(1L, _toastService.Current!.Sequence);

            // The refused add created no second line: the cart keeps its single
            // fully-reserved line.
            Assert.Single(cut.FindAll($"[data-testid='cart-line-{product.Id}']"));
        });
    }

    [Fact]
    public void UnitAdd_GateRefusesAgainstPrediction_CorrectsToastToError()
    {
        // The one window the pre-commit read cannot cover: an in-flight mutation
        // re-serialized ahead of this add behind the state's mutation gate, so the
        // gate refuses a product whose data still says addable (the mock returns
        // the typed refusal without changing its data). The success toast the
        // prediction raised is REPLACED by the refusal — no stale "agregado" on
        // screen (the #548 contract, kept as the backstop).
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan");
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
        {
            // Assertive alert semantics for the refusal — and no success toast anywhere.
            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));

            // The refused add put nothing in the cart.
            Assert.DoesNotContain(product.Name, cut.Find("aside").TextContent);
        });
    }

    [Fact]
    public void WeightModalConfirm_Refused_ShowsErrorToast_ModalStaysOpen()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        // Stock shrank after the modal rendered (raced sibling tab / concurrent sale):
        // the state's gate refuses the confirmed weight.
        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id), It.IsAny<decimal>()))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[data-testid='toast-host'] div[role='alert']");
            Assert.Contains("Producto sin stock", alert.TextContent);
            Assert.Empty(cut.FindAll("[data-testid='toast-host'] div[role='status']"));

            // The modal stays open so the shopper sees the refreshed Disponible and can
            // adjust the draft instead of losing it (POS confirm-add refusal parity).
            Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']"));
            Assert.DoesNotContain("Manzanas", cut.Find("aside").TextContent);
        });
    }

    // ── Up-front refusal convergence (task-storefront-snapshot-upfront-paths) ──
    // The weight modal opening with nothing addable left refuses BEFORE AddItem
    // (Confirm is disabled for every possible draft), so the catalog converges the
    // cart line's recorded snapshot with the card's fresh product DTO at that
    // moment. The unit path converges nothing of its own: its predicted refusal
    // still funnels into AddItem, whose refusal owns the correction.

    [Fact]
    public void WeightModal_OpenedBlocked_ConvergesLineSnapshot()
    {
        // The card's whole stock (5 kg) is already reserved by the cart: the modal
        // opens blocked (GetWeightMax pins at 0) and no confirm can ever fire — the
        // one up-front refusal moment on this path.
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = 5m,
            UnitType = CartItem.UnitTypeWeight,
            Stock = 185m // a stale-high snapshot the correction must converge away
        });
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);

        // The blocked open hands the fresh DTO to the cart once; the add itself
        // never happened (no confirm was possible).
        _cartState.Verify(c => c.RefreshStockSnapshot(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']")));
    }

    [Fact]
    public void WeightModal_OpenedWithRemainder_DoesNotConverge()
    {
        // An unblocked open proceeds to Confirm → AddItem; nothing sellable-blocked
        // exists, so no up-front correction fires (its refusals, if any, are the
        // add's own inside the cart state).
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        var cut = RenderWithProducts(product);

        AddProduct(cut, product);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='storefront-weight-modal']")));

        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }

    [Fact]
    public void UnitAdd_RefusedByPrediction_FunnelsIntoAddItem_NeverConvergesDirectly()
    {
        // The POS quick-add lesson, pinned for the storefront card: the pre-commit
        // prediction only chooses the toast — the add still goes to AddItem (the
        // gate's single owner), whose refusal corrects the snapshot. A direct
        // convergence here would always be a post-refresh no-op.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", availableStock: 4);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = product.AvailableStock,
            UnitType = product.UnitType,
            Stock = 185m
        });
        var cut = RenderWithProducts(product);

        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        AddProduct(cut, product);

        cut.WaitForAssertion(() =>
            Assert.Contains("Producto sin stock", cut.Find("[data-testid='toast-host'] div[role='alert']").TextContent));
        _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once);
        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }
}
