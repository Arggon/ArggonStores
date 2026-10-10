using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Storefront mobile cart discoverability (task-mobile-cart-discoverability-at-390)
/// at the page level: on viewports below lg the cart aside sits in flow after the
/// whole product grid, so the catalog must render the sticky mobile cart bar the
/// moment the cart gains its first line (count + total + "Ver carrito"), with the
/// bar absent while the cart is empty. The bar's scroll target must match the
/// aside element the bar addresses by id, and the action must invoke the
/// scrollReveal helper. Component-level rules are pinned separately in
/// StorefrontMobileCartBarTest; this class pins the integration wiring (catalog →
/// bar → aside) through the real add flow.
/// </summary>
public class StorefrontMobileCartDiscoverabilityTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();
    private readonly Mock<IStorefrontService> _storefrontService = new();
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public StorefrontMobileCartDiscoverabilityTest()
    {
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity));
        _cartState.Setup(c => c.GetTaxTotal()).Returns(() => _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.GetTotal()).Returns(() =>
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity) +
            _trackedItems.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate));
        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>()))
            .Callback<StorefrontProductDto>(p =>
            {
                if (!p.InStock) return;
                _trackedItems.Add(new CartItem
                {
                    ProductId = p.Id,
                    ProductName = p.Name,
                    UnitPrice = p.Price,
                    TaxRate = p.TaxRate,
                    Quantity = 1,
                    UnitType = p.UnitType
                });
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns((StorefrontProductDto p) => Task.FromResult(
                p.InStock ? CartAddOutcome.Added : CartAddOutcome.OutOfStock));
        _cartState.Setup(c => c.ClearCart())
            .Callback(() =>
            {
                _trackedItems.Clear();
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        // Loose JS mode (the shared registration's default): the page touches
        // several interop seams; the bar's own invocation is still assertable
        // through the recorded invocations below.
        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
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

    [Fact]
    public void Bar_HiddenOnEmptyCart_AppearsAfterFirstAdd_WithCountAndTotal()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 10m, taxRate: 0m);
        var cut = RenderWithProducts(product);

        // Empty cart: no discoverability affordance is needed (nothing to find).
        Assert.Empty(cut.FindAll("[data-testid='storefront-mobile-cart-bar']"));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));
        Assert.Contains("1 artículo", cut.Find("[data-testid='storefront-mobile-cart-bar-count']").TextContent);
        Assert.Contains("$10.00", cut.Find("[data-testid='storefront-mobile-cart-bar-total']").TextContent);
    }

    [Fact]
    public void ViewCart_AddressesTheAsideElement_AndInvokesTheScrollHelper()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 10m, taxRate: 0m);
        var cut = RenderWithProducts(product);

        // The aside element the bar addresses exists and carries the id (+ the
        // tabindex="-1" that makes the programmatic focus legal).
        var aside = cut.Find($"aside#{StorefrontMobileCartBar.CartAsideElementId}");
        Assert.Equal("-1", aside.GetAttribute("tabindex"));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();
        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));

        cut.Find("[data-testid='storefront-mobile-cart-bar-view']").Click();

        var invocation = JSInterop.VerifyInvoke("window.scrollReveal.toCartAside");
        Assert.Equal(StorefrontMobileCartBar.CartAsideElementId, invocation.Arguments[0]);
    }

    [Fact]
    public void Bar_Hides_WhenTheCartEmpties()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 10m, taxRate: 0m);
        var cut = RenderWithProducts(product);

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();
        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));

        _cartState.Object.ClearCart();

        cut.WaitForAssertion(() =>
            Assert.Empty(cut.FindAll("[data-testid='storefront-mobile-cart-bar']")));
    }
}
