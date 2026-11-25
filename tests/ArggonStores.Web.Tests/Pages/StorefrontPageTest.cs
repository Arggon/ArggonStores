using System.Net;
using ArggonStores.Web.Components.Storefront;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Pages;

public class StorefrontPageTest : BunitContext
{
    private const string Subdomain = "mi-tienda";

    private readonly Mock<IMarketplaceClientService> _marketplaceService;
    private readonly Mock<IStorefrontService> _storefrontService;
    private readonly Mock<IStorefrontCartState> _cartState;
    private readonly List<CartItem> _trackedItems = new();

    public StorefrontPageTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(
                new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                false, false, null, false));

        _storefrontService = new Mock<IStorefrontService>();
        _storefrontService
            .Setup(s => s.CreateOrUpdateCartAsync(It.IsAny<CreateOrUpdateCartRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicCartDto { Id = Guid.NewGuid() });

        _cartState = new Mock<IStorefrontCartState>();
        _cartState.Setup(c => c.Items).Returns(_trackedItems.AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.AreTaxesEnabled).Returns(true); _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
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
        _cartState.Setup(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()))
            .Callback<StorefrontProductDto, decimal>((p, quantity) =>
            {
                if (!p.InStock) return;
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
            .Returns((StorefrontProductDto p, decimal _) => Task.FromResult(
                p.InStock ? CartAddOutcome.Added : CartAddOutcome.OutOfStock));
        _cartState.Setup(c => c.ClearCart())
            .Callback(() =>
            {
                _trackedItems.Clear();
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        this.RegisterStorefrontServices(_marketplaceService.Object, _storefrontService.Object, _cartState.Object);
    }

    private readonly List<StorefrontCategoryDto> _categories = new();

    private void SetupCategories(params StorefrontCategoryDto[] categories)
    {
        _categories.Clear();
        _categories.AddRange(categories);
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(_categories, false, false, null, false));
    }

    private void VerifyProductsCalledOnce(Guid? categoryId) =>
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), categoryId, It.IsAny<CancellationToken>()),
            Times.Once);

    private void VerifyProductsCalledNever(Guid? categoryId) =>
        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(
                Subdomain, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), categoryId, It.IsAny<CancellationToken>()),
            Times.Never);

    [Fact]
    public void ProductCards_LinkToDetailRouteWithStoreQuery()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 2.5m);
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var link = cut.Find($"a[data-testid='storefront-product-link-{product.Id}']");
        Assert.Contains($"/product/{product.Id}?store={Subdomain}", link.GetAttribute("href"));
    }

    [Fact]
    public void SearchInput_HasAccessibleNameBeyondPlaceholder()
    {
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='storefront-search']")));

        var search = cut.Find("[data-testid='storefront-search']");
        Assert.Equal("Buscar productos", search.GetAttribute("aria-label"));
        Assert.Equal("Buscar productos...", search.GetAttribute("placeholder"));
    }

    [Fact]
    public void ProductPriceLabels_CompositeMoneyAndUnitFormat()
    {
        var weight = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 15.5m, unitType: "Weight", taxRate: 0.21m);
        var volume = StorefrontTestFixtures.MakeProduct(name: "Agua", price: 8m, unitType: "Volume", taxRate: 0.21m);
        var unit = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 4.9m, taxRate: 0.21m);
        _storefrontService.SetupProducts(weight, volume, unit);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("$18,76/kg", cut.Find($"article[data-testid='storefront-product-{weight.Id}']").TextContent);
        Assert.Contains("$9,68/lt", cut.Find($"article[data-testid='storefront-product-{volume.Id}']").TextContent);
        Assert.Contains("$5,93/und", cut.Find($"article[data-testid='storefront-product-{unit.Id}']").TextContent);
    }

    [Fact]
    public void Renders_ProductsFromMockedService()
    {
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 2.5m), StorefrontTestFixtures.MakeProduct(name: "Plátanos", price: 1.2m));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.Contains("$2,83", cut.Markup);
        Assert.Equal(2, cut.FindAll("article").Count);
    }

    [Fact]
    public void FirstCatalogCard_IsEagerHighPriority_OthersStayLazyWithoutFetchPriority()
    {
        var products = new[] { "Manzanas", "Plátanos", "Naranjas" }
            .Select(name =>
            {
                var product = StorefrontTestFixtures.MakeProduct(name: name);
                return product with { Images = ProductImageTestFixtures.MakeImages(1) };
            })
            .ToArray();
        _storefrontService.SetupProducts(products);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() =>
            Assert.Equal(3, cut.FindAll("img[data-testid^='storefront-product-image-']").Count));

        var images = cut.FindAll("img[data-testid^='storefront-product-image-']");
        Assert.Equal($"storefront-product-image-{products[0].Id}", images[0].GetAttribute("data-testid"));
        Assert.Equal("eager", images[0].GetAttribute("loading"));
        Assert.Equal("high", images[0].GetAttribute("fetchpriority"));

        Assert.All(images.Skip(1), image =>
        {
            Assert.Equal("lazy", image.GetAttribute("loading"));
            Assert.Null(image.GetAttribute("fetchpriority"));
        });
        Assert.Single(cut.FindAll("img[fetchpriority='high']"));
    }

    [Fact]
    public void AddToCart_InvokesCartSyncService()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas");
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar")).Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Contains("$2,83", cut.Find("aside").TextContent);
    }

    [Fact]
    public void OutOfStockProduct_CannotBeAddedToCart()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas Sin stock", inStock: false, availableStock: 0);
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas Sin stock", cut.Markup));

        Assert.Contains("Agotado", cut.Markup);
        Assert.Null(cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("Agregar")));

        _cartState.Verify(
            c => c.AddItem(It.IsAny<StorefrontProductDto>()),
            Times.Never);
    }

    [Fact]
    public void CartSync_WhenServerReturns404_ItemStillAppearsInCart()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas");
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Single(_trackedItems);
        Assert.Equal(product.Id, _trackedItems[0].ProductId);
    }

    [Fact]
    public void CartSync_AddMultipleItems_UpdatesCartSidebar()
    {
        var p1 = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Manzanas", price: 2.5m);
        var p2 = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Plátanos", price: 1.2m);
        _storefrontService.SetupProducts(p1, p2);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButtons = () => cut.FindAll("button").Where(b => b.TextContent.Contains("Agregar")).ToList();
        addButtons().First().Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Single(_trackedItems);

        addButtons().Last().Click();
        cut.WaitForAssertion(() => Assert.Equal(2, _trackedItems.Count));

        var expectedSubtotal = p1.Price + p2.Price;
        Assert.Equal(expectedSubtotal, _cartState.Object.GetSubTotal());
    }

    [Fact]
    public void CategoryChips_RenderOnePerApiCategory_PlusTodas()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var chipNames = cut.FindAll("[data-testid^='category-chip-']")
            .Select(b => b.TextContent.Trim())
            .ToList();
        Assert.Equal(new[] { "Todas", "Frutas", "Lácteos" }, chipNames);
        Assert.NotNull(cut.Find($"button[data-testid='category-chip-{frutas.Id}']"));
        Assert.NotNull(cut.Find($"button[data-testid='category-chip-{lacteos.Id}']"));
    }

    [Fact]
    public void CategoryChipClick_RequestsProductsWithCategoryId_AndMarksOnlyThatChipPressed()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();

        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));
        VerifyProductsCalledNever(lacteos.Id);

        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { $"category-chip-{frutas.Id}" }, pressed);

        var liveRegion = cut.Find("[data-testid='product-list-live-region']");
        Assert.Equal("polite", liveRegion.GetAttribute("aria-live"));
        Assert.Equal("true", liveRegion.GetAttribute("aria-atomic"));

        cut.WaitForAssertion(() =>
            Assert.Equal(
                "1 producto en la categoría Frutas.",
                cut.Find("[data-testid='product-list-live-region']").TextContent.Trim()));
    }

    [Fact]
    public void TodasChipClick_RequestsProductsWithNullCategoryId_AndIsOnlyPressedChip()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        _storefrontService.Invocations.Clear();
        cut.Find("button[data-testid='category-chip-all']").Click();

        cut.WaitForAssertion(() => VerifyProductsCalledOnce(null));
        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { "category-chip-all" }, pressed);

        cut.WaitForAssertion(() =>
            Assert.Equal(
                "Mostrando todos los productos (1).",
                cut.Find("[data-testid='product-list-live-region']").TextContent.Trim()));
    }

    [Fact]
    public void CategorySwitch_SameProductCount_AnnouncementsDifferByName()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var frutasAnnouncement = string.Empty;
        var lacteosAnnouncement = string.Empty;

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() =>
        {
            frutasAnnouncement = cut.Find("[data-testid='product-list-live-region']").TextContent.Trim();
            Assert.Equal("1 producto en la categoría Frutas.", frutasAnnouncement);
        });

        cut.Find($"button[data-testid='category-chip-{lacteos.Id}']").Click();
        cut.WaitForAssertion(() =>
        {
            lacteosAnnouncement = cut.Find("[data-testid='product-list-live-region']").TextContent.Trim();
            Assert.Equal("1 producto en la categoría Lácteos.", lacteosAnnouncement);
        });
    }

    [Fact]
    public void CategoriesRequestFails_RendersNoChips_ButProductsStillLoad()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(null, true, false, "categories failed", false));
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Single(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
        Assert.Single(cut.FindAll("article"));
    }

    [Fact]
    public void CategoriesRequestThrows_RendersNoChips_ButProductsStillLoad()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Single(cut.FindAll("[data-testid^='category-chip-']"));
        Assert.Single(cut.FindAll("article"));
    }

    [Fact]
    public void CartSummary_MixedTaxRates_ShowsPerRateIvaBreakdown()
    {
        var standardRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Manzanas", price: 10m);
        var higherRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Vino", price: 10m, taxRate: 0.21m);
        _storefrontService.SetupProducts(standardRate, higherRate);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButtons = () => cut.FindAll("button").Where(b => b.TextContent.Contains("Agregar")).ToList();
        addButtons().First().Click();
        cut.WaitForAssertion(() => Assert.Single(_trackedItems));
        addButtons().Last().Click();
        cut.WaitForAssertion(() => Assert.Equal(2, _trackedItems.Count));

        var summary = cut.Find("aside").TextContent;
        Assert.Contains("IVA 13%", summary);
        Assert.Contains("IVA 21%", summary);
        Assert.Contains("$1,30", summary);
        Assert.Contains("$2,10", summary);

        var rateRows = cut.FindAll("[data-testid^='cart-tax-rate-']");
        Assert.Equal(2, rateRows.Count);
        Assert.Contains("IVA 13%", rateRows[0].TextContent);
        Assert.Contains("IVA 21%", rateRows[1].TextContent);
    }

    [Fact]
    public void WeightProductAdd_OpensModal_DoesNotAddDirectly()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", unitType: "Weight", availableStock: 5);
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        Assert.Contains("storefront-weight-modal", cut.Markup);
        Assert.Contains("Disponible: 5 kg", cut.Markup);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>()), Times.Never);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public void WeightProductModalConfirm_AddsEnteredWeight()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 10m, unitType: "Weight", availableStock: 5);
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(
                c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id), 1.5m),
                Times.Once));
        _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Never);
        _cartState.Verify(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()), Times.Never);
        cut.WaitForAssertion(() => Assert.DoesNotContain("storefront-weight-modal", cut.Markup));
    }

    [Fact]
    public void WeightProductModalCancel_AddsNothing()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", unitType: "Weight", availableStock: 5);
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();
        StorefrontTestFixtures.EnterWeight(cut, "2");
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Cancelar").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("storefront-weight-modal", cut.Markup));
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>()), Times.Never);
        _cartState.Verify(c => c.AddItem(It.IsAny<StorefrontProductDto>(), It.IsAny<decimal>()), Times.Never);
        _cartState.Verify(c => c.UpdateQuantity(It.IsAny<Guid>(), It.IsAny<decimal>()), Times.Never);
    }

    [Fact]
    public void WeightProductModal_ShowsStockMinusInCartWeight()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", unitType: "Weight", availableStock: 5);
        _trackedItems.Add(new CartItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            UnitPrice = product.Price,
            TaxRate = product.TaxRate,
            Quantity = 2.0m,
            UnitType = product.UnitType,
        });
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        Assert.Contains("storefront-weight-modal", cut.Markup);
        Assert.Contains("Disponible: 3 kg", cut.Markup);
    }

    private void SetupStore(PublicStoreDto store) =>
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(store, false, false, null, false));

    [Fact]
    public void Footer_ShowsMerchantLegalIdentification_WhenStoreHasIt()
    {
        SetupStore(new PublicStoreDto
        {
            Id = Guid.NewGuid(),
            Name = "Mi Tienda",
            Subdomain = Subdomain,
            LegalName = "Mi Tienda S.R.L.",
            Cuit = "30-71234567-8",
            Address = "Av. Siempreviva 742",
            Email = "tienda@test.com"
        });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var footer = cut.Find("[data-testid='storefront-merchant-legal']");
        Assert.Contains("Datos del comercio", footer.TextContent);
        Assert.Contains("Mi Tienda S.R.L.", footer.TextContent);
        Assert.Contains("30-71234567-8", footer.TextContent);
        Assert.Contains("Av. Siempreviva 742", footer.TextContent);
        Assert.Contains("Ley 24.240 art. 4", footer.TextContent);
    }

    [Fact]
    public void Footer_FallsBackToStoreName_WhenLegalProfileIncomplete()
    {
        SetupStore(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var footer = cut.Find("[data-testid='storefront-merchant-legal']");
        Assert.Contains("Mi Tienda", footer.TextContent);
        Assert.DoesNotContain("CUIT", footer.TextContent);
    }

    [Fact]
    public void Hero_ShowsStoreFooterMessage_WhenSet()
    {
        SetupStore(new PublicStoreDto
        {
            Id = Guid.NewGuid(),
            Name = "Mi Tienda",
            Subdomain = Subdomain,
            FooterMessage = "Ventas mayoristas todos los viernes."
        });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Ventas mayoristas todos los viernes.", cut.Markup);
        Assert.DoesNotContain("Directo del campo a tu mesa", cut.Markup);
    }

    [Fact]
    public void Hero_ShowsNoTagline_WhenFooterMessageMissing()
    {
        SetupStore(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Empty(cut.FindAll("[data-testid='storefront-hero-message']"));
        Assert.DoesNotContain("Directo del campo a tu mesa", cut.Markup);
        Assert.DoesNotContain("la mejor calidad", cut.Markup);
    }

    [Fact]
    public void Hero_ShowsHours_WhenStoreHasHours()
    {
        SetupStore(new PublicStoreDto
        {
            Id = Guid.NewGuid(),
            Name = "Mi Tienda",
            Subdomain = Subdomain,
            Hours = "Lun-Sáb 8:00 - 18:00"
        });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Lun-Sáb 8:00 - 18:00", cut.Markup);
    }

    [Fact]
    public void Hero_OmitsHours_WhenStoreHasNoHours()
    {
        SetupStore(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain });
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.DoesNotContain("Lun-Sáb 8:00 - 18:00", cut.Markup);
        Assert.DoesNotContain(cut.FindAll(".material-symbols-outlined"), e => e.TextContent.Trim() == "schedule");
    }

    [Fact]
    public void UnitProductAdd_CallsAddItemOnce_NeverOpensModal()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", unitType: "Unit");
        _storefrontService.SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Pan", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once));
        Assert.DoesNotContain("Seleccionar cantidad", cut.Markup);
    }

    [Fact]
    public void StoreFetchedExactlyOnce_AcrossSearchCategoryAndPageChanges()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        SetupCategories(frutas);
        _storefrontService.SetupProducts(totalPages: 10, StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("[data-testid='storefront-search']").Input("manzanas");
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
                Times.Once));

        _marketplaceService.Verify(
            s => s.GetPublicStoreAsync(Subdomain, It.IsAny<CancellationToken>()),
            Times.Once);

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", It.IsAny<int>(), It.IsAny<int>(), frutas.Id, It.IsAny<CancellationToken>()),
                Times.Once));

        cut.Find("[data-testid='storefront-pagination'] button:last-child").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", 2, It.IsAny<int>(), frutas.Id, It.IsAny<CancellationToken>()),
                Times.Once));

        _marketplaceService.Verify(
            s => s.GetPublicStoreAsync(Subdomain, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void DeepLinkWithPageParam_RendersBranding_AndFetchesStoreOnce()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/?page=2", forceLoad: false);
        _storefrontService.SetupProducts(totalPages: 10, StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains("Mi Tienda", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains("Mostrando página 2 de 10", cut.Markup));

        _storefrontService.Verify(
            s => s.GetStorefrontProductsAsync(Subdomain, It.IsAny<string?>(), 2, It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.AtLeastOnce);
        _marketplaceService.Verify(
            s => s.GetPublicStoreAsync(Subdomain, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public void InitialFetches_RunConcurrently_ProductsWaitForStore()
    {
        var categoriesGate = new TaskCompletionSource();
        var storeGate = new TaskCompletionSource();
        var cartGate = new TaskCompletionSource();
        var categoriesStarted = 0;
        var storeStarted = 0;
        var cartStarted = 0;
        var productsStarted = 0;

        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback(() => categoriesStarted++)
            .Returns(new Func<string?, CancellationToken, Task<QueryResult<List<StorefrontCategoryDto>>>>(
                async (_, _) =>
                {
                    await categoriesGate.Task;
                    return new QueryResult<List<StorefrontCategoryDto>>(_categories, false, false, null, false);
                }));

        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => storeStarted++)
            .Returns(new Func<string, CancellationToken, Task<QueryResult<PublicStoreDto>>>(
                async (_, _) =>
                {
                    await storeGate.Task;
                    return new QueryResult<PublicStoreDto>(
                        new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain },
                        false, false, null, false);
                }));

        _cartState
            .Setup(c => c.InitializeAsync())
            .Callback(() => cartStarted++)
            .Returns(() => cartGate.Task);

        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Callback(() => productsStarted++)
            .ReturnsAsync(StorefrontGatingFixtures.MakeProductPage(StorefrontTestFixtures.MakeProduct(name: "Manzanas")));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        cut.WaitForAssertion(() => Assert.Equal(1, cartStarted));
        cut.WaitForAssertion(() => Assert.Equal(1, categoriesStarted));
        cut.WaitForAssertion(() => Assert.Equal(1, storeStarted));
        Assert.Equal(0, productsStarted);

        categoriesGate.SetResult();
        storeGate.SetResult();
        cartGate.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(1, productsStarted));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
    }

    [Fact]
    public void StaleCategoryResponse_Discarded_GridAndAnnouncementShowNewestCategory()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        var staleGate = new TaskCompletionSource();
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(null), StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        _storefrontService.SetupDelayedProducts(staleGate, StorefrontProductRequest.InCategory(frutas.Id), StorefrontTestFixtures.MakeProduct(name: "Producto Viejo Frutas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(lacteos.Id),
            StorefrontTestFixtures.MakeProduct(name: "Yogur"),
            StorefrontTestFixtures.MakeProduct(name: "Queso"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        cut.Find($"button[data-testid='category-chip-{lacteos.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(lacteos.Id));
        cut.WaitForAssertion(() => Assert.Contains("Yogur", cut.Markup));

        staleGate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Yogur", cut.Markup);
        Assert.Contains("Queso", cut.Markup);
        Assert.DoesNotContain("Producto Viejo Frutas", cut.Markup);
        Assert.Equal(
            "2 productos en la categoría Lácteos.",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { $"category-chip-{lacteos.Id}" }, pressed);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    [Fact]
    public void StaleResponse_Discarded_WhenFilterCleared_GridAndAnnouncementShowAllProducts()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        var staleGate = new TaskCompletionSource();
        SetupCategories(frutas, lacteos);
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(null),
            StorefrontTestFixtures.MakeProduct(name: "Manzanas"),
            StorefrontTestFixtures.MakeProduct(name: "Arroz"));
        _storefrontService.SetupDelayedProducts(staleGate, StorefrontProductRequest.InCategory(frutas.Id), StorefrontTestFixtures.MakeProduct(name: "Producto Viejo Frutas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        _storefrontService.Invocations.Clear();
        cut.Find("button[data-testid='category-chip-all']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(null));
        cut.WaitForAssertion(() => Assert.Contains("Arroz", cut.Markup));

        staleGate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Manzanas", cut.Markup);
        Assert.Contains("Arroz", cut.Markup);
        Assert.DoesNotContain("Producto Viejo Frutas", cut.Markup);
        Assert.Equal(
            "Mostrando todos los productos (2).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { "category-chip-all" }, pressed);
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    [Fact]
    public async Task StaleSearchResponse_Discarded_GridAndAnnouncementReflectNewestSearch()
    {
        var staleGate = new TaskCompletionSource();
        _storefrontService.SetupProducts(StorefrontProductRequest.ForSearch(string.Empty), StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        _storefrontService.SetupDelayedProducts(staleGate, StorefrontProductRequest.ForSearch("vieja"), StorefrontTestFixtures.MakeProduct(name: "Producto Viejo de Búsqueda"));
        _storefrontService.SetupProducts(StorefrontProductRequest.ForSearch("nueva"),
            StorefrontTestFixtures.MakeProduct(name: "Pan Integral"),
            StorefrontTestFixtures.MakeProduct(name: "Tostadas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find("[data-testid='storefront-search']").Input("vieja");
        await WaitUntil.WaitUntilAsync(
            () => CountProductCalls("vieja") >= 1,
            description: "debounced request for the stale search term started");

        cut.Find("[data-testid='storefront-search']").Input("nueva");
        await WaitUntil.WaitUntilAsync(
            () => CountProductCalls("nueva") >= 1,
            description: "debounced request for the newest search term started");
        cut.WaitForAssertion(() => Assert.Contains("Pan Integral", cut.Markup));

        staleGate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Pan Integral", cut.Markup);
        Assert.Contains("Tostadas", cut.Markup);
        Assert.DoesNotContain("Producto Viejo de Búsqueda", cut.Markup);
        Assert.Equal(
            "Mostrando resultados para 'nueva' (2).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    [Fact]
    public async Task DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var search = cut.Find("[data-testid='storefront-search']");
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("m"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("ma"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: seam);
        fakeTime.Advance(TimeSpan.FromMilliseconds(100));
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => search.Input("man"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: seam);

        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        cut.Render();
        Assert.Equal(0, CountProductCalls("man"));

        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        await seam.AwaitSeam();

        Assert.Equal(1, CountProductCalls("man"));
    }

    [Fact]
    public async Task DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input("manzanas"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        Catalog(cut).Dispose();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        var debounceTask = await seam.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountProductCalls("manzanas"));
    }

    [Fact]
    public async Task ActiveSearch_AnnouncesResultsForTerm_ClearingRestoresAllProductsCopy()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        var liveRegion = () => cut.Find("[data-testid='product-list-live-region']").TextContent.Trim();

        Assert.Equal("Mostrando todos los productos (1).", liveRegion());

        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input("man"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        await seam.AwaitSeam();
        cut.WaitForAssertion(() => Assert.Equal(
            "Mostrando resultados para 'man' (1).", liveRegion()));

        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input(""),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: seam);
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        await seam.AwaitSeam();
        cut.WaitForAssertion(() => Assert.Equal(
            "Mostrando todos los productos (1).", liveRegion()));
    }

    [Fact]
    public async Task ZeroResultSearch_RendersEmptyState_ClearAffordanceRestoresDefaultCatalog()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontProductRequest.ForSearch(string.Empty), StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.ForSearch("zzzqqq"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input("zzzqqq"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        await seam.AwaitSeam();

        cut.WaitForAssertion(() => Assert.Contains("No se encontraron productos", cut.Markup));
        Assert.Contains("No hay resultados para 'zzzqqq'", cut.Markup);
        Assert.Contains("search_off", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);

        var clear = cut.Find("[data-testid='storefront-clear-search']");
        Assert.Equal("Limpiar búsqueda", clear.TextContent.Trim());
        clear.Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.Equal("", cut.Find("[data-testid='storefront-search']").GetAttribute("value"));
        Assert.Equal(
            "Mostrando todos los productos (1).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
        Assert.Equal(2, CountProductCalls(string.Empty));
    }

    [Fact]
    public void ZeroResultCategory_RendersEmptyState_AllProductsAffordanceRestoresCatalog()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        SetupCategories(frutas);
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(null), StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(frutas.Id));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();

        cut.WaitForAssertion(() => Assert.Contains("No se encontraron productos", cut.Markup));
        Assert.Equal(
            "Ver todos los productos",
            cut.Find("[data-testid='storefront-clear-search']").TextContent.Trim());

        cut.Find("[data-testid='storefront-clear-search']").Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.Equal("true", cut.Find("button[data-testid='category-chip-all']").GetAttribute("aria-pressed"));
        Assert.Equal(
            "Mostrando todos los productos (1).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }

    [Fact]
    public void EmptyStore_NoFilters_RendersEmptyStateWithoutClearAffordance()
    {
        _storefrontService.SetupProducts();

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("No hay productos disponibles", cut.Markup));

        Assert.Contains("Esta tienda aún no tiene productos publicados.", cut.Markup);
        Assert.DoesNotContain("storefront-clear-search", cut.Markup);
        Assert.Equal(
            "Mostrando todos los productos (0).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
    }

    private static readonly int SearchParameterIndex = Array.FindIndex(
        typeof(IStorefrontService)
            .GetMethod(nameof(IStorefrontService.GetStorefrontProductsAsync))!
            .GetParameters(),
        p => p.Name == "search");

    private int CountProductCalls(string searchTerm) =>
        _storefrontService.Invocations.Count(i =>
            i.Method.Name == nameof(IStorefrontService.GetStorefrontProductsAsync)
            && Equals(i.Arguments[SearchParameterIndex], searchTerm));

    private static StorefrontCatalog Catalog(IRenderedComponent<Storefront> cut) =>
        cut.FindComponent<StorefrontCatalog>().Instance;
}
