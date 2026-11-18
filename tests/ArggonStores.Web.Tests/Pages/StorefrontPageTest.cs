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
            // Outcome-faithful (the cart state owns the stock gate): a refused add
            // reports OutOfStock so the components render the refusal notice.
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

    // Card -> detail navigation (task-issue-20, opción B de #297): every card in the
    // grid renders inside an anchor to /product/{id}?store={subdomain} so the detail
    // page's store-scoped GET-by-id can resolve the product.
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
    public void ProductPriceLabels_CompositeMoneyAndUnitFormat()
    {
        // Prices are stored net; the catalog shows the final price incl. 21% IVA
        // (bug-storefront-prices-exclude-iva): 15.50→18.755→18,76; 8→9,68; 4.90→5.929→5,93.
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
        // Final price incl. IVA (fixture rate 13%): 2.50 * 1.13 = 2.825 → $2,83.
        Assert.Contains("$2,83", cut.Markup);
        Assert.Equal(2, cut.FindAll("article").Count);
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
        // Design D4: the whole message must be announced atomically, not per changed digit.
        Assert.Equal("true", liveRegion.GetAttribute("aria-atomic"));

        // Task 3.3 (design D3): the filtered announcement names the selected category
        // and the number of products shown.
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

        // Task 3.3 (design D3): clearing the filter announces the all-products
        // message with the total count.
        cut.WaitForAssertion(() =>
            Assert.Equal(
                "Mostrando todos los productos (1).",
                cut.Find("[data-testid='product-list-live-region']").TextContent.Trim()));
    }

    // OpenSpec update-storefront-init-parallelism-and-filter-feedback, task 3.3
    // (design D3): switching between two categories that yield the SAME product
    // count must still produce different announcement texts — an identical text
    // would not be re-announced by assistive technologies (WCAG 4.1.3).
    [Fact]
    public void CategorySwitch_SameProductCount_AnnouncementsDifferByName()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        var lacteos = StorefrontTestFixtures.MakeCategory(name: "Lácteos");
        SetupCategories(frutas, lacteos);
        // Both categories resolve to the same single product, so only the category
        // name can differ between the two announcements.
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
            // The core regression: equal counts (1 and 1), yet the text differs
            // because each announcement names its own category — the two Equal
            // assertions above carry the check.
            Assert.Equal("1 producto en la categoría Lácteos.", lacteosAnnouncement);
        });
    }

    // Task 5.2: a categories failure must degrade gracefully — no chips, but the
    // product grid still renders and the page does not error.
    [Fact]
    public void CategoriesRequestFails_RendersNoChips_ButProductsStillLoad()
    {
        _storefrontService
            .Setup(s => s.GetStorefrontCategoriesAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<List<StorefrontCategoryDto>>(null, true, false, "categories failed", false));
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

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
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        Assert.Single(cut.FindAll("[data-testid^='category-chip-']")); // only "Todas"
        Assert.Single(cut.FindAll("article"));
    }

    // Tax summary tests (issue #77, extends fix-storefront-iva-label): with mixed
    // rates the cart summary renders one "IVA {rate}%" row per rate whose amounts
    // sum to the per-product tax total; the generic single row only remains for a
    // single rate (covered in StorefrontCartAsideTaxBreakdownTest).
    [Fact]
    public void CartSummary_MixedTaxRates_ShowsPerRateIvaBreakdown()
    {
        var standardRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Manzanas", price: 10m); // TaxRate 0.13
        var higherRate = StorefrontTestFixtures.MakeProduct(id: Guid.NewGuid(), name: "Vino", price: 10m, taxRate: 0.21m);
        _storefrontService.SetupProducts(standardRate, higherRate);

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        var addButtons = () => cut.FindAll("button").Where(b => b.TextContent.Contains("Agregar")).ToList();
        addButtons().First().Click();
        cut.WaitForAssertion(() => Assert.Single(_trackedItems));
        addButtons().Last().Click();
        cut.WaitForAssertion(() => Assert.Equal(2, _trackedItems.Count));

        // 10 * 1 * 0.13 = 1.30 and 10 * 1 * 0.21 = 2.10; rows sum to 3.40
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

    // Weight-branch tests (issue #263, task 2.3): Weight "Agregar" opens the modal
    // instead of adding directly; confirming adds the entered weight.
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
        _storefrontService.SetupProducts(product);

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

    // Merchant legal identification at the point of sale (Ley 24.240 art. 4; consumer
    // e-commerce gates): the storefront footer shows the store's legal name, CUIT,
    // address and contact when the store has them, and never invents missing values.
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
        // No invented tax data and no empty "CUIT:" label.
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
    // issue #691: the built-in tagline is gone; no replacement copy renders.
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

    // Unit (non-Weight) products keep the one-click add: exactly one AddItem and no modal.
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

    // Storefront-single-store-load, tasks 2.2: the store fetch moved to
    // OnInitializedAsync must happen exactly once per page visit — search (via the
    // 500 ms debounce timer), category change, and pagination must all reuse the
    // store loaded at initialization instead of re-fetching it.
    [Fact]
    public void StoreFetchedExactlyOnce_AcrossSearchCategoryAndPageChanges()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        SetupCategories(frutas);
        // Enough pages for the Next button to be enabled.
        _storefrontService.SetupProducts(totalPages: 10, StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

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

    // OpenSpec update-storefront-init-parallelism-and-filter-feedback, task 2.2
    // (design D1): the three independent initial fetches (cart init, categories,
    // store) must all start before any of them completes, and the products load must
    // start only after all three finish — proving both the parallelization and the
    // store-before-products ordering. Gating uses the shared
    // StorefrontGatingFixtures delayed-response helpers: TaskCompletionSource,
    // no real timing races.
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
            // Explicit Setup (not the shared SetupProducts helper, task-issue-11):
            // this test needs the request-started Callback to prove LoadProducts is
            // strictly after the WhenAll.
            .Callback(() => productsStarted++)
            .ReturnsAsync(StorefrontGatingFixtures.MakeProductPage(StorefrontTestFixtures.MakeProduct(name: "Manzanas")));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));

        // Overlap: all three initial fetches have started while none has completed
        // (each is parked on its gate), so LoadProducts — strictly after the WhenAll —
        // cannot have issued its request yet.
        cut.WaitForAssertion(() => Assert.Equal(1, cartStarted));
        cut.WaitForAssertion(() => Assert.Equal(1, categoriesStarted));
        cut.WaitForAssertion(() => Assert.Equal(1, storeStarted));
        Assert.Equal(0, productsStarted);

        categoriesGate.SetResult();
        storeGate.SetResult();
        cartGate.SetResult();

        // Ordering: products are requested exactly once, only after the gates
        // release, and the grid renders the result.
        cut.WaitForAssertion(() => Assert.Equal(1, productsStarted));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
    }

    // OpenSpec update-storefront-init-parallelism-and-filter-feedback, task 4.1
    // (design D6): category select while the previous category's response is still
    // in flight — the stale response must be discarded without touching the grid,
    // the live region (D5: stale responses never announce), the pressed chip, or the
    // error state. The gated fixtures are the shared StorefrontGatingFixtures
    // helpers (consolidated with the StorefrontPaginationTest pattern,
    // task-issue-11); the per-filter matchers stay mutually exclusive so one
    // request's response can be held in flight while a newer one supersedes it.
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

        // Frutas is requested first; its response is held in flight by the gate.
        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        // Lácteos supersedes it before Frutas ever answers.
        cut.Find($"button[data-testid='category-chip-{lacteos.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(lacteos.Id));
        cut.WaitForAssertion(() => Assert.Contains("Yogur", cut.Markup));

        // The stale Frutas response lands late; it must never reach the grid, the
        // announcement (which must still name only Lácteos), or the error state.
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

    // Task 4.1, second direction: select then clear ("Todas") — the stale category
    // response must not overwrite the all-products grid or the all-products
    // announcement either.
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

        // Frutas is requested first; its response is held in flight by the gate.
        cut.Find($"button[data-testid='category-chip-{frutas.Id}']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(frutas.Id));

        // "Todas" supersedes it before Frutas ever answers. Invocations are cleared
        // first so the null-category request is counted on its own — the initial load
        // was also unfiltered (same convention as TodasChipClick_RequestsProducts...).
        _storefrontService.Invocations.Clear();
        cut.Find("button[data-testid='category-chip-all']").Click();
        cut.WaitForAssertion(() => VerifyProductsCalledOnce(null));
        cut.WaitForAssertion(() => Assert.Contains("Arroz", cut.Markup));

        // The stale Frutas response lands late; the grid, announcement, and pressed
        // chip must all still describe the unfiltered state.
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

    // OpenSpec update-storefront-init-parallelism-and-filter-feedback, task 4.2
    // (design D6): a debounced search load superseded by a newer search must have
    // its late response discarded — grid and live region reflect only the newest
    // search. The 500 ms System.Timers.Timer is real and is flushed by observing the
    // debounced request itself: bUnit's WaitForAssertion only re-checks on renders,
    // and a gated (parked) response never renders, so the request-start wait uses the
    // repo's WaitUntil helper (same rationale as its other callers). The response
    // race itself stays fully deterministic via the TaskCompletionSource gate.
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

        // First debounced load — response held in flight by the gate.
        cut.Find("[data-testid='storefront-search']").Input("vieja");
        await WaitUntil.WaitUntilAsync(
            () => CountProductCalls("vieja") >= 1,
            description: "debounced request for the stale search term started");

        // A newer search supersedes it before the first response lands (the input
        // restarts the debounce timer; its request is awaited the same way).
        cut.Find("[data-testid='storefront-search']").Input("nueva");
        await WaitUntil.WaitUntilAsync(
            () => CountProductCalls("nueva") >= 1,
            description: "debounced request for the newest search term started");
        cut.WaitForAssertion(() => Assert.Contains("Pan Integral", cut.Markup));

        // The stale search response lands late; it must never reach the grid, the
        // announcement must keep the newest load's count, and no error may surface.
        staleGate.SetResult();
        cut.WaitForQuiescence();

        Assert.Contains("Pan Integral", cut.Markup);
        Assert.Contains("Tostadas", cut.Markup);
        Assert.DoesNotContain("Producto Viejo de Búsqueda", cut.Markup);
        // task-issue-54: with a search active the announcement names the search term.
        Assert.Equal(
            "Mostrando resultados para 'nueva' (2).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        Assert.DoesNotContain("No se pudieron cargar los productos", cut.Markup);
    }

    // Task-issue-56: the search debounce is a Task.Delay through the injected
    // TimeProvider, so a FakeTimeProvider (registered before render) makes the
    // 500 ms quiet period fully deterministic — no real timer waits.
    [Fact]
    public async Task DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Three rapid keystrokes: each must cancel the previous pending delay.
        // Each keystroke waits for DELIVERY (the seam reference is reassigned
        // synchronously inside the handler) before touching the fake clock: under
        // full-suite load bUnit can post the handler, and advancing before it runs
        // shifts the quiet period past the test's advances (the live-dumped stall in
        // bug-webtests-full-suite-flakes-under-load).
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

        // 300 ms after the last keystroke the quiet period is not yet complete:
        // no load may have started for the final term.
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        cut.Render();
        Assert.Equal(0, CountProductCalls("man"));

        // Completing the 500 ms quiet period fires exactly one load for the last
        // term. The delay continuation is asynchronous, so instead of polling the
        // mock on a wall clock (which lost the race under full-suite parallel load —
        // bug-debouncedsearch-bunit-test-is-flaky-under-load), advance the fake clock
        // and await the component's debounce task itself: RunDebouncedSearchLoadAsync
        // only completes after InvokeAsync(LoadProducts) has run, and LoadProducts
        // records the fetch invocation synchronously before its first await.
        // AwaitSeam bounds the await so CPU starvation fails the test instead of
        // hanging the whole runner (task-bound-debounce-seam-await-under-load).
        fakeTime.Advance(TimeSpan.FromMilliseconds(300));
        await seam.AwaitSeam();

        Assert.Equal(1, CountProductCalls("man"));
    }

    // Task-issue-56: disposing mid-debounce cancels the pending delay (linked to
    // disposeCts), so advancing the clock afterwards must neither fetch nor throw
    // — the debounce task observes cancellation and exits silently.
    [Fact]
    public async Task DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));

        // Deliver the keystroke (seam rescheduled) before disposing, so a late
        // posted handler cannot race the disposal's cancellation
        // (bug-webtests-full-suite-flakes-under-load).
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input("manzanas"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        // Dispose before the quiet period completes; the pending delay must cancel.
        // Disposed directly on the catalog component (cut.Dispose tears down the
        // renderer) so the catalog's IDisposable.Dispose is what runs here — the
        // debounce machinery moved there with the catalog extraction (spec 056).
        Catalog(cut).Dispose();
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));

        // Harden against the async-continuation race (same rationale as the rapid
        // keystrokes test): await the debounce task to quiescence instead of a bare
        // Task.Yield. RunDebouncedSearchLoadAsync swallows the expected
        // OperationCanceledException, so this completes normally whether the delay
        // was cancelled or (regression) allowed to run.
        var debounceTask = await seam.AwaitSeam();

        Assert.True(debounceTask.IsCompleted);
        Assert.Equal(0, CountProductCalls("manzanas"));
    }

    // task-issue-54: with an active search the announcement must name the search
    // context ("resultados para '<término>'"), never "todos los productos", and
    // clearing the search must return to the all-products wording. The debounce
    // runs through the FakeTimeProvider (task-issue-56 seam) so the load is
    // deterministic.
    [Fact]
    public async Task ActiveSearch_AnnouncesResultsForTerm_ClearingRestoresAllProductsCopy()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        _storefrontService.SetupProducts(StorefrontTestFixtures.MakeProduct(name: "Manzanas"));

        var cut = Render<Storefront>(p => p.Add(s => s.Subdomain, Subdomain));
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        var liveRegion = () => cut.Find("[data-testid='product-list-live-region']").TextContent.Trim();

        // Unfiltered catalog keeps the all-products wording.
        Assert.Equal("Mostrando todos los productos (1).", liveRegion());

        // Each keystroke waits for delivery before advancing the fake clock
        // (DebounceScheduleSync, bug-webtests-full-suite-flakes-under-load).
        var seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input("man"),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: Catalog(cut).SearchDebounceTaskForTests);
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        await seam.AwaitSeam();
        cut.WaitForAssertion(() => Assert.Equal(
            "Mostrando resultados para 'man' (1).", liveRegion()));

        // Clearing the search restores the unfiltered wording.
        seam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => cut.Find("[data-testid='storefront-search']").Input(""),
            () => Catalog(cut).SearchDebounceTaskForTests,
            known: seam);
        fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        await seam.AwaitSeam();
        cut.WaitForAssertion(() => Assert.Equal(
            "Mostrando todos los productos (1).", liveRegion()));
    }

    // bug-storefront-zero-result-search-no-message: a search with no matches must
    // render the shared EmptyState (search_off + explicit copy) with a
    // clear-search affordance — the grid area used to go completely blank, with
    // only the sr-only live region announcing "(0)". The affordance must clear
    // the query and restore the default catalog. Debounce driven through the
    // FakeTimeProvider seam (task-issue-56) for determinism.
    [Fact]
    public async Task ZeroResultSearch_RendersEmptyState_ClearAffordanceRestoresDefaultCatalog()
    {
        var fakeTime = new FakeTimeProvider();
        Services.AddSingleton<TimeProvider>(fakeTime);
        // The unfiltered catalog has products; the "zzzqqq" search returns an empty page.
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

        // Explicit empty state instead of a blank grid; the copy names the term
        // and uses the same search_off presentation as /marketplace/stores.
        cut.WaitForAssertion(() => Assert.Contains("No se encontraron productos", cut.Markup));
        Assert.Contains("No hay resultados para 'zzzqqq'", cut.Markup);
        Assert.Contains("search_off", cut.Markup);
        Assert.DoesNotContain("Manzanas", cut.Markup);

        // The affordance clears the query and restores the default catalog: the
        // input empties, the unfiltered grid returns, and the announcement and
        // empty state both fall back to the unfiltered copy.
        var clear = cut.Find("[data-testid='storefront-clear-search']");
        Assert.Equal("Limpiar búsqueda", clear.TextContent.Trim());
        clear.Click();
        cut.WaitForAssertion(() => Assert.Contains("Manzanas", cut.Markup));
        Assert.Equal("", cut.Find("[data-testid='storefront-search']").GetAttribute("value"));
        Assert.Equal(
            "Mostrando todos los productos (1).",
            cut.Find("[data-testid='product-list-live-region']").TextContent.Trim());
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
        // Initial boot + the clear action: exactly one unfiltered refetch beyond
        // the first load (no debounce replay for the cleared term).
        Assert.Equal(2, CountProductCalls(string.Empty));
    }

    // Same empty state for a category filter with no matches; with no search term
    // active the affordance labels the all-products action, and clearing also
    // resets the pressed chip back to "Todas" (ClearSearch clears both filters).
    [Fact]
    public void ZeroResultCategory_RendersEmptyState_AllProductsAffordanceRestoresCatalog()
    {
        var frutas = StorefrontTestFixtures.MakeCategory(name: "Frutas");
        SetupCategories(frutas);
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(null), StorefrontTestFixtures.MakeProduct(name: "Manzanas"));
        _storefrontService.SetupProducts(StorefrontProductRequest.InCategory(frutas.Id)); // zero matches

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

    // A store with genuinely zero products (no filters active) gets the explicit
    // empty copy with NO clear affordance — there is no filter to clear — while
    // the zero-count announcement stays intact.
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

    // Number of GetStorefrontProductsAsync invocations carrying an exact search
    // term. The argument is resolved by parameter NAME instead of a positional
    // Arguments[1] read, so a reordering of the GetStorefrontProductsAsync
    // signature cannot silently misread the count (task-issue-11, review N5).
    private static readonly int SearchParameterIndex = Array.FindIndex(
        typeof(IStorefrontService)
            .GetMethod(nameof(IStorefrontService.GetStorefrontProductsAsync))!
            .GetParameters(),
        p => p.Name == "search");

    private int CountProductCalls(string searchTerm) =>
        _storefrontService.Invocations.Count(i =>
            i.Method.Name == nameof(IStorefrontService.GetStorefrontProductsAsync)
            && Equals(i.Arguments[SearchParameterIndex], searchTerm));

    // The search-debounce machinery lives on the StorefrontCatalog child since the
    // spec-056 extraction; the seam and dispose surface moved with it.
    private static StorefrontCatalog Catalog(IRenderedComponent<Storefront> cut) =>
        cut.FindComponent<StorefrontCatalog>().Instance;
}
