using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;













public class StorefrontSubdomainChangeTest : BunitContext
{
    private const string StoreA = "tienda-alfa";
    private const string StoreB = "tienda-beta";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontSubdomainChangeTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Tienda Alfa", Subdomain = StoreA },
                false, false, null, false));
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(StoreB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Tienda Beta", Subdomain = StoreB },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto> { StorefrontTestFixtures.MakeCategory(name: "Frutas") },
                false, false, null, false));
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto> { StorefrontTestFixtures.MakeCategory(name: "Verduras") },
                false, false, null, false));
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreA, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductsPage(StorefrontTestFixtures.MakeProduct(name: "Manzanas")));
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreB, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ProductsPage(StorefrontTestFixtures.MakeProduct(name: "Zanahorias")));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private static QueryResult<PaginatedResponse<StorefrontProductDto>> ProductsPage(params StorefrontProductDto[] products) =>
        new(new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.ToList().AsReadOnly(),
            TotalCount = products.Length,
            PageSize = 24,
        }, false, false, null, false);



    private void SetupStoreANotFound()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(StoreA, It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                null, false, true, "Store not found.", false, 0, 404));
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(StoreA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                null, false, true, "Store not found.", false, 0, 404));
    }

    private IRenderedComponent<Storefront> RenderStoreA() =>
        Render<Storefront>(p => p.Add(s => s.Subdomain, StoreA));




    [Fact]
    public void SameComponentNavigation_StoreAToStoreB_RendersStoreBData()
    {
        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));
        Assert.Contains("Tienda Alfa", cut.Markup);
        Assert.Contains("Frutas", cut.Markup);



        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));


        Assert.Contains("Tienda Beta", cut.Markup);
        Assert.DoesNotContain("Tienda Alfa", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);
        Assert.Contains("Verduras", cut.Markup);
        Assert.DoesNotContain("Frutas", cut.Markup);



        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                StoreB, It.IsAny<string?>(), 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);



        _cartState.Verify(c => c.SetSubdomain(StoreB), Times.Once);
        _cartState.Verify(c => c.InitializeAsync(), Times.Exactly(2));
    }




    [Fact]
    public void NavigationFromNotFoundStoreToValidStore_DoesNotShowNotFoundState()
    {
        SetupStoreANotFound();

        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Tienda no encontrada", cut!.Markup));

        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));

        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.DoesNotContain("Tienda no encontrada", cut.Markup);
        Assert.Contains("Tienda Beta", cut.Markup);
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
        Assert.Single(cut.FindAll("article"));
    }



    [Fact]
    public void SubdomainChange_ResetsSearchTerm_AndLoadsStoreBWithoutFilters()
    {
        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        cut.Find("[data-testid='storefront-search']").Input("limon");

        cut.Render(p => p.Add(s => s.Subdomain, StoreB));

        cut.WaitForAssertion(() => Assert.Contains("Zanahorias", cut.Markup));



        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                StoreB, "", 1, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        Assert.Equal(string.Empty, cut.Find("[data-testid='storefront-search']").GetAttribute("value"));
    }





    [Fact]
    public void SameSubdomainNavigation_WithReturnParams_StillProcessesPaymentReturn()
    {
        var orderId = Guid.NewGuid();
        var tokenKey = $"order_token_{orderId}";
        JSInterop.Setup<string>("localStorage.getItem", tokenKey).SetResult("tok-123");
        _storefrontService
            .Setup(s => s.GetOrderStatusAsync("tok-123", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<EcommerceOrderDto>(
                new EcommerceOrderDto { Id = orderId, OrderToken = "tok-123", PaymentStatus = "approved" },
                false, false, null, false));

        var cut = RenderStoreA();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/?orderId={orderId}&paymentStatus=approved", forceLoad: false);

        cut.WaitForAssertion(() => Assert.Contains("Estado del pedido", cut.Markup));
        _cartState.Verify(c => c.InitializeAsync(), Times.Once);
    }
}
