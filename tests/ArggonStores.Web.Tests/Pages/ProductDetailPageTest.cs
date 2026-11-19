using ArggonStores.Web.Pages;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

// Product detail page (task-issue-20, opción B de #297): route /product/{Id} with the
// store subdomain traveling as ?store= (every storefront call is subdomain-scoped,
// issue #27). Covers: product data rendering, add-to-cart through the SAME
// IStorefrontCartState the catalog uses, the unknown-product EmptyState path, the
// weight/unit quantity semantics, the already-in-cart hint
// (task-add-already-in-cart-hint-on-product-detail-page), and the store-required
// state when the ?store= context is missing entirely
// (task-product-detail-without-store-context).
public class ProductDetailPageTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedCart = new();

    public ProductDetailPageTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _storefrontService = new Mock<IStorefrontService>();
        _cartState = StorefrontTestFixtures.CreateCartState(_trackedCart);
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.InitializeAsync()).Returns(Task.CompletedTask);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private void SetupProduct(StorefrontProductDto product)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductAsync(product.Id, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(product, false, false, null, false));
    }

    private void SetupProductNotFound(Guid id)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductAsync(id, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StorefrontProductDto>(null, false, true, null, false, 0, (int)System.Net.HttpStatusCode.NotFound));
    }

    private IRenderedComponent<ProductDetail> RenderDetail(Guid productId)
    {
        Nav.NavigateTo($"/product/{productId}?store={Subdomain}", forceLoad: false);
        return Render<ProductDetail>(p => p.Add(c => c.Id, productId));
    }

    [Fact]
    public async Task RendersProductNamePriceDescriptionAndStock()
    {
        var product = StorefrontTestFixtures.MakeProduct(
            name: "Manzanas Fuji", price: 3.25m, unitType: "Weight", availableStock: 12, taxRate: 0.21m);
        product = product with { Description = "Dulces y crocantes" };
        SetupProduct(product);

        var cut = RenderDetail(product.Id);

        // OnParametersSetAsync does the fetch; wait for the loading skeleton to clear.
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas Fuji", cut.Find("[data-testid='product-detail-name']").TextContent));
        // Final price incl. 21% IVA (bug-storefront-prices-exclude-iva): 3.25 * 1.21 = 3.9325 → $3,93.
        Assert.Contains("$3,93/kg", cut.Find("[data-testid='product-detail-price']").TextContent);
        Assert.Contains("Dulces y crocantes", cut.Find("[data-testid='product-detail-description']").TextContent);
        var stock = cut.Find("[data-testid='product-detail-stock']").TextContent;
        // Real stock copy (task-storefront-stock-reservation), not a generic "Disponible".
        Assert.Contains("Quedan 12 kg", stock);
    }

    [Fact]
    public async Task AddToCart_UnitProduct_InvokesCartStateWithQuantityOne()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 20);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));

        cut.Find("button[data-testid='product-detail-add']").Click();

        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task AddToCart_WeightProduct_UsesStepperQuantityWithHalfKiloSteps()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Weight", availableStock: 10);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        // Weight seed quantity is the minimum sellable increment (0.5 kg).
        cut.Find("button[data-testid='product-detail-add']").Click();
        _cartState.Verify(c => c.AddItem(product, 0.5m), Times.Once);

        // One button step adds another 0.5 kg (ButtonStep contract: 0.5 on the
        // product-detail page by product decision — storefront surfaces use 0.1).
        cut.Find("button[aria-label='Aumentar cantidad']").Click();
        cut.Find("button[data-testid='product-detail-add']").Click();
        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task AddToCart_SameCartStateInstance_AsStorefront()
    {
        // The page must mutate the IStorefrontCartState singleton (same cart as the
        // catalog grid), and must scope it with SetSubdomain like Storefront.razor does.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 20);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));
        cut.Find("button[data-testid='product-detail-add']").Click();

        _cartState.Verify(c => c.SetSubdomain(Subdomain), Times.AtLeastOnce);
        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
    }

    [Fact]
    public async Task UnknownProduct_ShowsNotFoundEmptyState()
    {
        var id = Guid.NewGuid();
        SetupProductNotFound(id);

        var cut = RenderDetail(id);

        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Producto no encontrado", cut.Markup));
        Assert.Contains("El producto que buscas no existe o ya no está disponible", cut.Markup);
    }

    // task-product-detail-without-store-context: the detail's GET-by-id is
    // store-scoped (issue #27), so without ?store= (shared link, stale bookmark)
    // the page cannot resolve any product. It must render the explicit
    // store-required state — message + link to the stores listing — never the
    // generic failure copy, and it must not fire the doomed empty-subdomain
    // request (nor scope the cart to an empty subdomain).
    [Fact]
    public async Task NoStoreParam_RendersStoreRequiredState_NotGenericError()
    {
        var id = Guid.NewGuid();

        Nav.NavigateTo($"/product/{id}", forceLoad: false);
        var cut = Render<ProductDetail>(p => p.Add(c => c.Id, id));

        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Tienda no especificada", cut.Markup));
        Assert.Contains("No se puede mostrar este producto sin la tienda a la que pertenece", cut.Markup);
        // The natural path back: the stores listing (same target as StoreDetail's
        // "Volver a tiendas").
        Assert.Contains("href=\"/marketplace/stores\"", cut.Markup);
        Assert.NotNull(cut.Find("[data-testid='product-detail-back-to-stores']"));

        // Not the generic load failure, and no product view either.
        Assert.DoesNotContain("No se pudo cargar el producto", cut.Markup);
        Assert.DoesNotContain("Producto no encontrado", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid='product-detail-name']"));

        // Short-circuit: no fetch with an empty subdomain, no cart scoping.
        _storefrontService.Verify(
            s => s.GetStorefrontProductAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _cartState.Verify(c => c.SetSubdomain(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task OutOfStockProduct_ShowsAgotado_AndNoAddControl()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Unit", inStock: false, availableStock: 0);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.Contains("Agotado", cut.Find("[data-testid='product-detail-out-of-stock']").TextContent);
        Assert.Empty(cut.FindAll("button[data-testid='product-detail-add']"));
        // The in-cart hint is scoped to the in-stock branch: plain out-of-stock keeps
        // the Agotado chip and never claims the product is in the cart.
        Assert.DoesNotContain("Ya está en tu carrito", cut.Markup);
    }

    [Fact]
    public async Task ProductFullyInCart_ShowsHint_AndDisablesAdd()
    {
        // Weight product: available 10 kg, all 10 kg already in the cart → the
        // addable ceiling pins at 0 (CartQuantityMath sum, unit-type filtered) and
        // Agregar disables. The hint explains the disabled state instead of leaving
        // it silent (task-add-already-in-cart-hint-on-product-detail-page).
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Weight", availableStock: 10);
        SetupProduct(product);
        _trackedCart.Add(StorefrontTestFixtures.MakeItem(id: product.Id, quantity: 10m, unitType: "Weight"));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.Contains("Ya está en tu carrito", cut.Find("[data-testid='product-detail-in-cart-hint']").TextContent);
        Assert.True(cut.Find("button[data-testid='product-detail-add']").HasAttribute("disabled"));
        // The stepper stays within a valid range: the ceiling is 0, so no further
        // increment is offered (and AddItem is never reached).
        Assert.True(cut.Find("button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public async Task ProductPartiallyInCart_NoHint_StepperAllowsRemainder()
    {
        // Unit product: available 5, 2 already in the cart → the remainder (3) is
        // still addable, so no hint and a live stepper/button.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 5);
        SetupProduct(product);
        _trackedCart.Add(StorefrontTestFixtures.MakeItem(id: product.Id, quantity: 2m, unitType: "Unit"));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.Empty(cut.FindAll("[data-testid='product-detail-in-cart-hint']"));
        Assert.False(cut.Find("button[data-testid='product-detail-add']").HasAttribute("disabled"));
        Assert.False(cut.Find("button[aria-label='Aumentar cantidad']").HasAttribute("disabled"));

        // From the seed of 1, one button step reaches 2 and the add carries it.
        cut.Find("button[aria-label='Aumentar cantidad']").Click();
        cut.Find("button[data-testid='product-detail-add']").Click();
        _cartState.Verify(c => c.AddItem(product, 2m), Times.Once);
    }

    [Fact]
    public async Task AddToCart_RefusedByGate_ShowsRefusalNotice_NotSuccess()
    {
        // CanAdd is the page's affordance pre-gate; the cart state owns the gate
        // (spec storefront-cart-quantity-115). A typed OutOfStock here (stock shrank
        // between render and commit) must surface the refusal notice, not the success
        // one — same copy as the catalog's refusal. The page renders inside
        // PublicLayout, which has no toast host; the assertion pins the service call
        // the layout-level host would render (missing-host gap reported separately).
        var toastService = new Mock<IToastService>();
        Services.AddSingleton(toastService.Object); // last registration wins

        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 5);
        SetupProduct(product);
        _cartState.Setup(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id), It.IsAny<decimal>()))
            .Returns(Task.FromResult(CartAddOutcome.OutOfStock));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));

        cut.Find("button[data-testid='product-detail-add']").Click();

        _cartState.Verify(c => c.AddItem(product, 1m), Times.Once);
        toastService.Verify(s => s.Show("Producto sin stock", ToastType.Error), Times.Once);
        toastService.Verify(s => s.Show("Producto agregado al carrito", ToastType.Success), Times.Never);
    }

    // ── Up-front refusal convergence (task-storefront-snapshot-upfront-paths) ──
    // A load landing blocked by stock — the Agotado branch (no add row at all), or
    // MaxQuantity pinned at 0 (Agregar disabled, the cart reserves everything) —
    // refuses BEFORE AddItem, so the page converges the cart line's recorded
    // snapshot with the product it just fetched (the freshest stock the storefront
    // holds). A load with a live remainder converges nothing: its adds funnel into
    // AddItem, whose refusal owns the correction.

    [Fact]
    public async Task Load_OutOfStockProduct_ConvergesLineSnapshot()
    {
        var product = StorefrontTestFixtures.MakeProduct(
            name: "Manzanas", price: 3m, unitType: "Unit", inStock: false, availableStock: 0);
        SetupProduct(product);
        _trackedCart.Add(StorefrontTestFixtures.MakeItem(id: product.Id, quantity: 5m, unitType: "Unit"));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Agotado", cut.Find("[data-testid='product-detail-out-of-stock']").TextContent));

        _cartState.Verify(c => c.RefreshStockSnapshot(product), Times.Once);
        // The blocked load is not an add: the cart is never asked to mutate.
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public async Task Load_FullyInCart_ConvergesLineSnapshot()
    {
        // Available 10 kg, all 10 kg already reserved: MaxQuantity pins at 0 and
        // Agregar disables — the second up-front refusal moment on this page.
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 3m, unitType: "Weight", availableStock: 10);
        SetupProduct(product);
        _trackedCart.Add(StorefrontTestFixtures.MakeItem(id: product.Id, quantity: 10m, unitType: "Weight"));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Ya está en tu carrito", cut.Find("[data-testid='product-detail-in-cart-hint']").TextContent));

        _cartState.Verify(c => c.RefreshStockSnapshot(product), Times.Once);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public async Task Load_WithLiveRemainder_DoesNotConverge()
    {
        // A load the shopper can act on proceeds through AddItem (whose refusal
        // corrects): the page holds no up-front refusal, so it converges nothing.
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 1.5m, unitType: "Unit", availableStock: 5);
        SetupProduct(product);
        _trackedCart.Add(StorefrontTestFixtures.MakeItem(id: product.Id, quantity: 2m, unitType: "Unit"));

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Pan", cut.Find("[data-testid='product-detail-name']").TextContent));

        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }

    [Fact]
    public async Task Load_ProductNotFound_DoesNotConverge()
    {
        // No product DTO — nothing to converge the line with.
        var id = Guid.NewGuid();
        SetupProductNotFound(id);

        var cut = RenderDetail(id);
        await cut.WaitForAssertionAsync(() => Assert.Contains("Producto no encontrado", cut.Markup));

        _cartState.Verify(c => c.RefreshStockSnapshot(It.IsAny<StorefrontProductDto>()), Times.Never);
    }

    // ── Image carousel (spec-product-images-147) ─────────────────────────────
    // The page renders the product's ordered image set through the shared carousel;
    // a product without images keeps the ProductEmoji placeholder.

    [Fact]
    public async Task ProductWithImages_RendersCarousel_StartingAtPrimaryImage()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var product = StorefrontTestFixtures.MakeProduct(
            name: "Manzanas", price: 3m, unitType: "Unit", availableStock: 5);
        product = product with { Images = images };
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.NotNull(cut.Find("[data-testid='product-carousel']"));
        Assert.Equal(images[0].Url, cut.Find("[data-testid='product-carousel-image']").GetAttribute("src"));
        Assert.Equal("1 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.NotNull(cut.Find("[data-testid='product-carousel-next']"));
        Assert.Equal(3, cut.FindAll("button[data-testid^='product-carousel-thumb-']").Count);
    }

    [Fact]
    public async Task ProductWithoutImages_RendersEmojiFallback_NoCarouselImage()
    {
        var product = StorefrontTestFixtures.MakeProduct(
            name: "Manzanas", price: 3m, unitType: "Unit", availableStock: 5);
        SetupProduct(product);

        var cut = RenderDetail(product.Id);
        await cut.WaitForAssertionAsync(() =>
            Assert.Contains("Manzanas", cut.Find("[data-testid='product-detail-name']").TextContent));

        Assert.Empty(cut.FindAll("[data-testid='product-carousel-image']"));
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-counter']"));
        Assert.Contains(ProductEmoji.GetEmoji(product.Name, product.CategoryName), cut.Markup);
    }
}
