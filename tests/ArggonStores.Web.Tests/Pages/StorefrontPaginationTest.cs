using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;




public class StorefrontPaginationTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontPaginationTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto>(), false, false, null, false));

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private void VerifyProductsCalledWithPage(int page, Times times) =>
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string>(), page, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            times);



    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private IElement PaginationNav() => cut!.Find("nav[data-testid='storefront-pagination']");

    private IRenderedComponent<Storefront>? cut;

    private (IElement anterior, IElement siguiente) PagerButtons()
    {
        var buttons = PaginationNav().QuerySelectorAll("button").ToList();
        return (buttons[0], buttons[^1]);
    }



    [Fact]
    public void Pagination_Hidden_WhenSinglePage()
    {
        _storefrontService.SetupProducts(totalPages: 1, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));
    }

    [Fact]
    public void Pagination_Hidden_WhenZeroPages()
    {
        _storefrontService.SetupProducts(totalPages: 0, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        Assert.Empty(cut.FindAll("nav[data-testid='storefront-pagination']"));
    }

    [Fact]
    public void Pagination_Rendered_WhenMultiplePages_WithAriaCurrent()
    {
        _storefrontService.SetupProducts(totalPages: 3, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var nav = PaginationNav();
        Assert.Equal("paginación", nav.GetAttribute("aria-label"));

        var counter = nav.QuerySelector("[aria-current='page']");
        Assert.NotNull(counter);
        Assert.Contains("Mostrando página 1 de 3", counter!.TextContent);
    }

    [Fact]
    public void SiguienteClick_RequestsPage2_AndUpdatesCounter()
    {
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 3, MakeProduct("Manzanas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(2), totalPages: 3, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();

        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        VerifyProductsCalledWithPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", PaginationNav().TextContent);
    }

    [Fact]
    public void AnteriorDisabled_OnFirstPage()
    {
        _storefrontService.SetupProducts(totalPages: 3, MakeProduct("Manzanas"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (anterior, siguiente) = PagerButtons();
        Assert.True(anterior.IsDisabled());
        Assert.False(siguiente.IsDisabled());
    }

    [Fact]
    public void SiguienteDisabled_OnLastPage()
    {
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 2, MakeProduct("Manzanas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(2), totalPages: 2, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));



        var (anterior, lastSiguiente) = PagerButtons();
        Assert.False(anterior.IsDisabled());
        Assert.True(lastSiguiente.IsDisabled());
    }

    [Fact]
    public void PagerButtons_DisabledAndNavAriaBusy_WhileTransitionInFlight()
    {
        var gate = new TaskCompletionSource();
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 2, MakeProduct("Manzanas"));
        _storefrontService.SetupDelayedProducts(gate, StorefrontProductRequest.OnPage(2), totalPages: 2, MakeProduct("Plátanos Página 2"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();


        cut.Render();
        var (anterior, loadingSiguiente) = PagerButtons();
        Assert.True(anterior.IsDisabled());
        Assert.True(loadingSiguiente.IsDisabled());
        Assert.Equal("true", PaginationNav().GetAttribute("aria-busy"));

        gate.SetResult();



        cut.WaitForAssertion(() =>
        {
            cut.Render();
            Assert.Contains("Plátanos Página 2", cut.Markup);
        });
        var (doneAnterior, doneSiguiente) = PagerButtons();
        Assert.False(doneAnterior.IsDisabled());

        Assert.True(doneSiguiente.IsDisabled());
        Assert.Equal("false", PaginationNav().GetAttribute("aria-busy"));
    }






    [Fact]
    public void StalePageResponse_Discarded_GridShowsNewestPageOnly()
    {
        var page2Gate = new TaskCompletionSource();
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 3, MakeProduct("Manzanas"));
        _storefrontService.SetupDelayedProducts(page2Gate, StorefrontProductRequest.OnPage(2), totalPages: 3, MakeProduct("Viejo Producto Página 2"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(3), totalPages: 3, MakeProduct("Nuevo Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        siguiente.Click();

        cut.WaitForAssertion(() => Assert.Contains("Nuevo Producto Página 3", cut!.Markup));


        page2Gate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Nuevo Producto Página 3", cut.Markup);
        Assert.DoesNotContain("Viejo Producto Página 2", cut.Markup);
        Assert.Contains("Mostrando página 3 de 3", PaginationNav().TextContent);
    }

    [Fact]
    public void CancelledRequest_DoesNotShowProductsLoadError()
    {
        var page2Gate = new TaskCompletionSource();
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 3, MakeProduct("Manzanas"));
        _storefrontService.SetupDelayedProducts(page2Gate, StorefrontProductRequest.OnPage(2), throwOnRelease: () => new OperationCanceledException(), totalPages: 3, MakeProduct("Producto Página 2"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(3), totalPages: 3, MakeProduct("Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        siguiente.Click();

        cut.WaitForAssertion(() => Assert.Contains("Producto Página 3", cut!.Markup));

        page2Gate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Producto Página 3", cut.Markup);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }





    [Fact]
    public void StalePageResponse_Discarded_WhenLocationChangedSupersedesRequest()
    {
        var page2Gate = new TaskCompletionSource();
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 3, MakeProduct("Manzanas"));
        _storefrontService.SetupDelayedProducts(page2Gate, StorefrontProductRequest.OnPage(2), totalPages: 3, MakeProduct("Viejo Producto Página 2"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(3), totalPages: 3, MakeProduct("Nuevo Producto Página 3"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));




        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        VerifyProductsCalledWithPage(2, Times.Once());



        Nav.NavigateTo("/?page=3", forceLoad: false);
        cut.WaitForAssertion(() => Assert.Contains("Nuevo Producto Página 3", cut!.Markup));
        VerifyProductsCalledWithPage(3, Times.Once());



        page2Gate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Nuevo Producto Página 3", cut.Markup);
        Assert.DoesNotContain("Viejo Producto Página 2", cut.Markup);
        Assert.Contains("Mostrando página 3 de 3", PaginationNav().TextContent);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }







    [Fact]
    public void PageSwap_ReplacesProductCards_ByIdentity_NotByPosition()
    {
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(1), totalPages: 2,
            MakeProduct("Pagina1 A"), MakeProduct("Pagina1 B"), MakeProduct("Pagina1 C"));
        _storefrontService.SetupProducts(StorefrontProductRequest.OnPage(2), totalPages: 2,
            MakeProduct("Pagina2 Unico"));

        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Equal(3, cut!.FindComponents<ArggonStores.Web.Components.ProductCard>().Count));
        var page1Cards = cut.FindComponents<ArggonStores.Web.Components.ProductCard>()
            .Select(c => c.Instance)
            .ToList();

        var (_, siguiente) = PagerButtons();
        siguiente.Click();

        cut.WaitForAssertion(() => Assert.Contains("Pagina2 Unico", cut!.Markup));
        var page2Cards = cut.FindComponents<ArggonStores.Web.Components.ProductCard>();
        Assert.Single(page2Cards);
        Assert.DoesNotContain(page1Cards, old => ReferenceEquals(old, page2Cards[0].Instance));
        Assert.DoesNotContain("Pagina1", cut.Markup);
    }
}
