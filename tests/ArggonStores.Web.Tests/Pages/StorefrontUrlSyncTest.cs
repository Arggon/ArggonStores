using AngleSharp.Dom;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ArggonStores.Web.Tests.Common;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Pages;








public class StorefrontUrlSyncTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;

    public StorefrontUrlSyncTest()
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


        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object,
            _cartState.Object, timeProvider: new FakeTimeProvider());
    }

    private void SetupPagedProducts(int totalPages, params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    PageSize = 24,
                    TotalCount = totalPages * 24,
                },
                false, false, null, false));
    }

    private void SetupPagedProductsForPage(int page, int totalPages, params StorefrontProductDto[] items)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.Is<int>(p => p == page), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = items.ToList().AsReadOnly(),
                    PageSize = 24,
                    TotalCount = totalPages * 24,
                },
                false, false, null, false));
    }

    private void VerifyProductsCalledWithPage(int page, Times times) =>
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string>(), page, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            times);

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private BunitNavigationManager TestNav => Services.GetRequiredService<BunitNavigationManager>();

    private IRenderedComponent<Storefront>? cut;

    private IElement PaginationNav() => cut!.Find("nav[data-testid='storefront-pagination']");

    private (IElement anterior, IElement siguiente) PagerButtons()
    {
        var buttons = PaginationNav().QuerySelectorAll("button").ToList();
        return (buttons[0], buttons[^1]);
    }

    private void RenderAt(string uri)
    {
        Nav.NavigateTo(uri, forceLoad: false);
        cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
    }



    [Fact]
    public void DeepLink_Page3_LoadsPage3()
    {
        SetupPagedProductsForPage(3, totalPages: 5, MakeProduct("Paging Peras"));
        SetupPagedProductsForPage(1, totalPages: 5, MakeProduct("Manzanas Inesperadas"));

        RenderAt("/?page=3");

        cut!.WaitForAssertion(() => Assert.Contains("Paging Peras", cut!.Markup));
        VerifyProductsCalledWithPage(3, Times.Once());
        VerifyProductsCalledWithPage(1, Times.Never());
        Assert.Contains("Mostrando página 3 de 5", PaginationNav().TextContent);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("page=")]
    [InlineData("99999999999999")]
    public void DeepLink_InvalidPageValue_FallsBackToPage1(string pageValue)
    {
        SetupPagedProducts(totalPages: 3, MakeProduct("Manzanas"));



        var query = pageValue == "page=" ? "page=" : $"page={pageValue}";
        RenderAt($"/?{query}");

        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));
        VerifyProductsCalledWithPage(1, Times.Once());
        VerifyProductsCalledWithPage(It.Is<int>(p => p > 1), Times.Never());
    }






    [Fact]
    public void DeepLink_DuplicatePageKey_FirstMatchWins()
    {
        SetupPagedProductsForPage(2, totalPages: 5, MakeProduct("Peras Página 2"));
        SetupPagedProductsForPage(999, totalPages: 5, MakeProduct("Producto Página 999"));

        RenderAt("/?page=2&page=999");

        cut!.WaitForAssertion(() => Assert.Contains("Peras Página 2", cut!.Markup));
        VerifyProductsCalledWithPage(2, Times.Once());
        VerifyProductsCalledWithPage(999, Times.Never());
        Assert.Contains("Mostrando página 2 de 5", PaginationNav().TextContent);
    }

    [Fact]
    public void DeepLink_EncodedPageKey_BehavesLikePageParam_WriterLeavesSinglePageKey()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));
        SetupPagedProductsForPage(3, totalPages: 3, MakeProduct("Cerezas Página 3"));

        RenderAt("/?%70age=2");








        cut!.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        VerifyProductsCalledWithPage(2, Times.Once());
        VerifyProductsCalledWithPage(1, Times.Never());

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Cerezas Página 3", cut!.Markup));


        Assert.DoesNotContain("%70age", Nav.Uri);
        Assert.EndsWith("?page=3", Nav.Uri);
    }




    [Fact]
    public void UserPageChange_PushesHistoryEntry_WithPageParam()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        RenderAt("/");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var pushesBefore = TestNav.History.Count();
        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));


        var entry = TestNav.History.First();
        Assert.Equal(pushesBefore + 1, TestNav.History.Count());
        Assert.Contains("page=2", entry.Uri);
        Assert.False(entry.Options.ForceLoad);
        Assert.False(entry.Options.ReplaceHistoryEntry);
    }

    [Fact]
    public void ProgrammaticReset_CategoryFilter_RemovesPageParam_WithReplaceSemantics()
    {
        var categoryId = Guid.NewGuid();
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(
                new List<StorefrontCategoryDto> { new() { Id = categoryId, Name = "Lácteos" } },
                false, false, null, false));
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        RenderAt("/");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        var pushesAfterUserChange = TestNav.History.Count();

        var chip = cut.Find($"button[data-testid='category-chip-{categoryId}']");
        chip.Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));



        Assert.Equal(pushesAfterUserChange, TestNav.History.Count());
        var entry = TestNav.History.First();
        Assert.True(entry.Options.ReplaceHistoryEntry);
        Assert.DoesNotContain("page=", Nav.Uri);
    }

    [Fact]
    public void UserPageChange_PreservesOtherQueryParams_AndFragment()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        RenderAt("/?utm_source=boletin#catalogo");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));

        Assert.Contains("utm_source=boletin", Nav.Uri);
        Assert.EndsWith("#catalogo", Nav.Uri);
        Assert.Contains("page=2", Nav.Uri);
    }




    [Fact]
    public void LocationChanged_ToDifferentPage_LoadsThatPage_Once()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));
        SetupPagedProductsForPage(3, totalPages: 3, MakeProduct("Cerezas Página 3"));

        RenderAt("/");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));


        Nav.NavigateTo("/?page=3", forceLoad: false);
        cut.WaitForAssertion(() => Assert.Contains("Cerezas Página 3", cut!.Markup));
        VerifyProductsCalledWithPage(3, Times.Once());


        Nav.NavigateTo("/?page=2", forceLoad: false);
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        VerifyProductsCalledWithPage(2, Times.Once());
        Assert.Contains("Mostrando página 2 de 3", PaginationNav().TextContent);
    }

    [Fact]
    public void OwnNavigation_FromUserPageChange_DoesNotDoubleLoad()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        RenderAt("/");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));



        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));

        VerifyProductsCalledWithPage(2, Times.Once());
        VerifyProductsCalledWithPage(1, Times.Once());
    }

    [Fact]
    public void SearchInput_OnPage2_RemovesPageParam_ViaReplace()
    {
        SetupPagedProductsForPage(1, totalPages: 3, MakeProduct("Manzanas"));
        SetupPagedProductsForPage(2, totalPages: 3, MakeProduct("Plátanos Página 2"));

        RenderAt("/");
        cut!.WaitForAssertion(() => Assert.Contains("Manzanas", cut!.Markup));

        var (_, siguiente) = PagerButtons();
        siguiente.Click();
        cut.WaitForAssertion(() => Assert.Contains("Plátanos Página 2", cut!.Markup));
        var pushesAfterUserChange = TestNav.History.Count();



        cut.Find("input[data-testid='storefront-search']").Input("limón");

        Assert.Equal(pushesAfterUserChange, TestNav.History.Count());
        Assert.True(TestNav.History.First().Options.ReplaceHistoryEntry);
        Assert.DoesNotContain("page=", Nav.Uri);
        Assert.DoesNotContain("limón", Nav.Uri);
    }




    [Fact]
    public void DeepLink_BeyondLastPage_ClampsToLastPage_WithoutLoop()
    {
        SetupPagedProductsForPage(9, totalPages: 2, MakeProduct("Fuera De Rango"));
        SetupPagedProductsForPage(2, totalPages: 2, MakeProduct("Peras Última Página"));

        RenderAt("/?page=9");

        cut!.WaitForAssertion(() => Assert.Contains("Peras Última Página", cut!.Markup));
        Assert.Contains("Mostrando página 2 de 2", PaginationNav().TextContent);



        VerifyProductsCalledWithPage(9, Times.Once());
        VerifyProductsCalledWithPage(2, Times.Once());


        Assert.Contains("page=2", Nav.Uri);
        var entry = TestNav.History.First();
        Assert.True(entry.Options.ReplaceHistoryEntry);
    }
}
