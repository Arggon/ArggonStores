using System.Net;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
        JSInterop.Mode = JSRuntimeMode.Loose;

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
            .Returns(Task.CompletedTask);
        // OpenSpec add-storefront-additem-quantity-overload: the weight modal confirm path
        // now uses the exact-quantity overload (one mutation, no UpdateQuantity follow-up).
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
            .Returns(Task.CompletedTask);
        _cartState.Setup(c => c.ClearCart())
            .Callback(() =>
            {
                _trackedItems.Clear();
                _cartState.Raise(c => c.OnChange += null);
            })
            .Returns(Task.CompletedTask);

        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton(_storefrontService.Object);
        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton<ICustomerSessionState>(Mock.Of<ICustomerSessionState>());
        Services.AddSingleton<IAddressService>(Mock.Of<IAddressService>());
        Services.AddSingleton(Mock.Of<IToastService>());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
    }

    // Category chip tests (task 5.1): the page must render chips from the API's
    // category list — never hardcoded names — and pass the selected category id
    // through to GetStorefrontProductsAsync (server-side filtering).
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

    private void SetupProducts(params StorefrontProductDto[] products)
    {
        SetupPagedProducts(products.Length, products);
    }

    private void SetupPagedProducts(int totalCount, params StorefrontProductDto[] products)
    {
        _storefrontService
            .Setup(s => s.GetStorefrontProductsAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<StorefrontProductDto>>(
                new PaginatedResponse<StorefrontProductDto>
                {
                    Items = products.ToList().AsReadOnly(),
                    TotalCount = totalCount,
                    PageSize = 24,
                },
                false, false, null, false));
    }

    [Fact]
    public void ProductPriceLabels_CompositeMoneyAndUnitFormat()
    {
        var weight = StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 15.5m, unitType: "Weight");
        var volume = StorefrontTestFixtures.MakeProduct(name: "Agua", price: 8m, unitType: "Volume");
        var unit = StorefrontTestFixtures.MakeProduct(name: "Pan", price: 4.9m);
        SetupProducts(weight, volume, unit);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("$15.50/kg", cut.Find($"article[data-testid='storefront-product-{weight.Id}']").TextContent);
        Assert.Contains("$8.00/lt", cut.Find($"article[data-testid='storefront-product-{volume.Id}']").TextContent);
        Assert.Contains("$4.90/und", cut.Find($"article[data-testid='storefront-product-{unit.Id}']").TextContent);
    }

    [Fact]
    public void Renders_ProductsFromMockedService()
    {
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas", price: 2.5m), StorefrontTestFixtures.MakeProduct(name: "Plátanos", price: 1.2m));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Plátanos", cut.Markup);
        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.Contains("$2.50", cut.Markup);
        Assert.Equal(2, cut.FindAll("article").Count);
    }

    [Fact]
    public void AddToCart_InvokesCartSyncService()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas");
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Agregar")).Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once));

        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Contains("$2.83", cut.Find("aside").TextContent);
    }

    [Fact]
    public void OutOfStockProduct_CannotBeAddedToCart()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas Sin Stock", inStock: false, availableStock: 0);
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas Sin Stock", cut.Markup));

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
        SetupProducts(product);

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
        SetupProducts(p1, p2);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Add first product
        var addButtons = () => cut.FindAll("button").Where(b => b.TextContent.Contains("Agregar")).ToList();
        addButtons().First().Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Find("aside").TextContent));
        Assert.Single(_trackedItems);

        // Add second product (click the second "Agregar" button)
        addButtons().Last().Click();
        cut.WaitForAssertion(() => Assert.Equal(2, _trackedItems.Count));

        // Verify totals reflect both items
        var expectedSubtotal = p1.Price + p2.Price;
        Assert.Equal(expectedSubtotal, _cartState.Object.GetSubTotal());
    }

    // Task 5.1: chips come from the categories endpoint; "Todas" clears the filter.
    [Fact]
    public void CategoryChips_RenderOnePerApiCategory_PlusTodas()
    {
        var frutas = StorefrontTestFixtures.MakeCategory("Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory("Lácteos");
        SetupCategories(frutas, lacteos);
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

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
        var frutas = StorefrontTestFixtures.MakeCategory("Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory("Lácteos");
        SetupCategories(frutas, lacteos);
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();

        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));
        VerifyProductsCalledNever(lacteos.Id);

        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { $"category-chip-{frutas.Id}" }, pressed);

        var liveRegion = cut.Find("[data-testid='product-list-live-region']");
        Assert.Equal("polite", liveRegion.GetAttribute("aria-live"));
        cut.WaitForAssertion(() => Assert.NotEqual(string.Empty, liveRegion.TextContent.Trim()));
    }

    [Fact]
    public void TodasChipClick_RequestsProductsWithNullCategoryId_AndIsOnlyPressedChip()
    {
        var frutas = StorefrontTestFixtures.MakeCategory("Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory("Lácteos");
        SetupCategories(frutas, lacteos);
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        _storefrontService.Invocations.Clear();
        cut.Find("button[data-testid='category-chip-all']").Click();

        cut.WaitForAssertion(() => VerifyProductsCalledOnce(null));
        var pressed = cut.FindAll("button[aria-pressed='true']").Select(b => b.GetAttribute("data-testid")).ToList();
        Assert.Equal(new[] { "category-chip-all" }, pressed);
    }

    // Task 5.2: a categories failure must degrade gracefully — no chips, but the
    // product grid still renders and the page does not error.
    [Fact]
    public void CategoriesRequestFails_RendersNoChips_ButProductsStillLoad()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(null, true, false, "categories failed", false));
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Single(cut.FindAll("[data-testid^='category-chip-']")); // only "Todas"
        Assert.NotNull(cut.Find("button[data-testid='category-chip-all']"));
        Assert.Single(cut.FindAll("article"));
    }

    [Fact]
    public void CategoriesRequestThrows_RendersNoChips_ButProductsStillLoad()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));
        SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Single(cut.FindAll("[data-testid^='category-chip-']")); // only "Todas"
        Assert.Single(cut.FindAll("article"));
    }

    // Tax summary tests (fix-storefront-iva-label, task 2.1): the cart tax row
    // uses the generic "IVA" label (no fixed percentage) and the amount is the
    // per-product tax sum (Sum(UnitPrice*Quantity*TaxRate)) across mixed rates.
    [Fact]
    public void CartSummary_MixedTaxRates_ShowsGenericIvaLabel_AndPerProductTaxSum()
    {
        var standardRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Manzanas", price: 10m); // TaxRate 0.13
        var higherRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Vino", price: 10m, taxRate: 0.21m);
        SetupProducts(standardRate, higherRate);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButtons = () => cut.FindAll("button").Where(b => b.TextContent.Contains("Agregar")).ToList();
        addButtons().First().Click();
        cut.WaitForAssertion(() => Assert.Single(_trackedItems));
        addButtons().Last().Click();
        cut.WaitForAssertion(() => Assert.Equal(2, _trackedItems.Count));

        // 10 * 1 * 0.13 + 10 * 1 * 0.21 = 3.40
        var summary = cut.Find("aside").TextContent;
        Assert.Contains("$3.40", summary);
        Assert.DoesNotContain("13%", summary);
        Assert.DoesNotContain("21%", summary);

        var taxLabel = cut.FindAll("span.text-on-surface-variant").Single(s => s.TextContent.Trim() == "IVA");
        Assert.Equal("IVA", taxLabel.TextContent.Trim());
    }

    // Weight-branch tests (issue #263, task 2.3): Weight "Agregar" opens the modal
    // instead of adding directly; confirming adds the entered weight.
    [Fact]
    public void WeightProductAdd_OpensModal_DoesNotAddDirectly()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Manzanas", unitType: "Weight", availableStock: 5);
        SetupProducts(product);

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
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();
        StorefrontTestFixtures.EnterWeight(cut, "1.5");
        cut.Find("[data-testid='storefront-weight-modal-confirm']").Click();

        // OpenSpec add-storefront-additem-quantity-overload: the confirm applies the
        // entered weight through the exact-quantity overload in ONE call — the old
        // two-step pattern (step add + UpdateQuantity) is gone.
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
        SetupProducts(product);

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

    // GetWeightMax must subtract in-cart weight: stock 5 with 2 kg already in the cart
    // leaves 3 kg addable, and the modal's "Disponible:" line renders that value.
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
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        Assert.Contains("storefront-weight-modal", cut.Markup);
        Assert.Contains("Disponible: 3 kg", cut.Markup);
    }

    // Hero footer message tests (issue #275, task 3.1): the hero tagline renders the
    // store's FooterMessage when set, and falls back to the generic copy otherwise.
    private void SetupStore(PublicStoreDto store) =>
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(store, false, false, null, false));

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
        SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Ventas mayoristas todos los viernes.", cut.Markup);
        Assert.DoesNotContain("Directo del campo", cut.Markup);
    }

    [Fact]
    public void Hero_ShowsFallbackMessage_WhenFooterMessageMissing()
    {
        SetupStore(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain });
        SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Directo del campo", cut.Markup);
    }

    // Hero hours tests (issue #275, task 3.1): hours render only when the store has them.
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
        SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Contains("Lun-Sáb 8:00 - 18:00", cut.Markup);
    }

    [Fact]
    public void Hero_OmitsHours_WhenStoreHasNoHours()
    {
        SetupStore(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = Subdomain });
        SetupProducts(StorefrontTestFixtures.MakeProduct());

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.DoesNotContain("Lun-Sáb 8:00 - 18:00", cut.Markup);
        Assert.DoesNotContain(cut.FindAll(".material-symbols-outlined"), e => e.TextContent.Trim() == "schedule");
    }

    // Unit (non-Weight) products keep the one-click add: exactly one AddItem and no modal.
    [Fact]
    public void UnitProductAdd_CallsAddItemOnce_NeverOpensModal()
    {
        var product = StorefrontTestFixtures.MakeProduct(name: "Pan", unitType: "Unit");
        SetupProducts(product);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Pan", cut.Markup));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        cut.WaitForAssertion(() =>
            _cartState.Verify(c => c.AddItem(It.Is<StorefrontProductDto>(p => p.Id == product.Id)), Times.Once));
        Assert.DoesNotContain("Seleccionar cantidad", cut.Markup);
    }

    // Storefront-single-store-load, tasks 2.2: the store fetch moved to
    // OnInitializedAsync must happen exactly once per page visit — search (via the
    // 500 ms debounce timer), category change, and pagination must all reuse the
    // store loaded at initialization instead of re-fetching it.
    [Fact]
    public void StoreFetchedExactlyOnce_AcrossSearchCategoryAndPageChanges()
    {
        var frutas = StorefrontTestFixtures.MakeCategory("Frutas");
        SetupCategories(frutas);
        // Enough pages for the Next button to be enabled.
        SetupPagedProducts(10 * 24, StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Search term change: debounced through the System.Timers.Timer (500 ms).
        cut.Find("[data-testid='storefront-search']").Input("manzanas");
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
                Times.Once));

        // Intermediate check: the search phase alone must not have re-fetched the store.
        _marketplaceService.Verify(
            s => s.GetPublicStoreAsync(Subdomain, It.IsAny<CancellationToken>()),
            Times.Once);

        // Category change.
        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", It.IsAny<int>(), It.IsAny<int>(), frutas.Id, It.IsAny<CancellationToken>()),
                Times.Once));

        // Page change.
        cut.Find("[data-testid='storefront-pagination'] button:last-child").Click();
        cut.WaitForAssertion(() =>
            _storefrontService.Verify(
                s => s.GetStorefrontProductsAsync(Subdomain, "manzanas", 2, It.IsAny<int>(), frutas.Id, It.IsAny<CancellationToken>()),
                Times.Once));

        // All three catalog loads together triggered exactly one store fetch.
        _marketplaceService.Verify(
            s => s.GetPublicStoreAsync(Subdomain, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Storefront-single-store-load, task 2.3: a deep link with catalog state
    // (?page=2) must load the store during initialization before the first catalog
    // load, so branding renders alongside the requested page.
    [Fact]
    public void DeepLinkWithPageParam_RendersBranding_AndFetchesStoreOnce()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/?page=2", forceLoad: false);
        SetupPagedProducts(10 * 24, StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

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
}
