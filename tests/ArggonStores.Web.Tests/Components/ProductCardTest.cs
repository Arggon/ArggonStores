using ArggonStores.Web.Components;

namespace ArggonStores.Web.Tests.Components;

public class ProductCardTest : BunitContext
{
    private StorefrontProductDto Product(string name, decimal price, string unitType, bool inStock = true) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Price = price,
        TaxRate = 0.21m,
        UnitType = unitType,
        InStock = inStock,
        AvailableStock = inStock ? 50 : 0,
    };

    [Fact]
    public void RendersNamePriceAndAddButton()
    {
        var product = Product("Manzanas", 15.5m, "Weight");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { }));

        var card = cut.Find($"article[data-testid='storefront-product-{product.Id}']");
        Assert.Contains("Manzanas", card.TextContent);
        Assert.Contains("$15,50/kg", card.TextContent);

        var addBtn = cut.Find($"button[data-testid='storefront-add-{product.Id}']");
        Assert.Contains("Agregar", addBtn.TextContent);
    }

    [Fact]
    public void PriceLabel_CompositeMoneyAndUnitFormat()
    {
        var weight = Product("Manzanas", 15.5m, "Weight");
        var volume = Product("Agua", 8m, "Volume");
        var unit = Product("Pan", 4.9m, "Unit");

        var weightCard = Render<ProductCard>(p => p.Add(c => c.Product, weight).Add(c => c.OnAddToCart, _ => { }));
        Assert.Contains("$15,50/kg", weightCard.Find($"article[data-testid='storefront-product-{weight.Id}']").TextContent);

        var volumeCard = Render<ProductCard>(p => p.Add(c => c.Product, volume).Add(c => c.OnAddToCart, _ => { }));
        Assert.Contains("$8,00/lt", volumeCard.Find($"article[data-testid='storefront-product-{volume.Id}']").TextContent);

        var unitCard = Render<ProductCard>(p => p.Add(c => c.Product, unit).Add(c => c.OnAddToCart, _ => { }));
        Assert.Contains("$4,90/und", unitCard.Find($"article[data-testid='storefront-product-{unit.Id}']").TextContent);
    }

    [Theory]
    [InlineData("₡", "₡15,50/kg")]
    [InlineData("S/", "S/15,50/kg")]
    public void PriceLabel_WithConfiguredCurrencySymbol_PrefixesSymbol(string symbol, string expected)
    {
        var product = Product("Manzanas", 15.5m, "Weight");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { })
            .Add(c => c.CurrencySymbol, symbol));

        Assert.Contains(expected, cut.Find($"article[data-testid='storefront-product-{product.Id}']").TextContent);
    }

    [Theory]
    [InlineData(null, "$15,50/kg")]
    [InlineData("", "$15,50/kg")]
    [InlineData("   ", "$15,50/kg")]
    public void PriceLabel_WithMissingOrBlankCurrencySymbol_FallsBackToDollar(string? symbol, string expected)
    {
        var product = Product("Manzanas", 15.5m, "Weight");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { })
            .Add(c => c.CurrencySymbol, symbol));

        Assert.Contains(expected, cut.Find($"article[data-testid='storefront-product-{product.Id}']").TextContent);
    }

    [Fact]
    public void StockLine_ShowsRealRemainingUnits_InsteadOfDisponiblePlaceholder()
    {
        var product = Product("Pan", 4.9m, "Unit") with { AvailableStock = 3 };

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        Assert.Equal("Quedan 3 unidades", cut.Find($"[data-testid='storefront-stock-{product.Id}']").TextContent.Trim());
        Assert.DoesNotContain("Disponible", cut.Markup);
    }

    [Fact]
    public void StockLine_OutOfStock_ShowsAgotado()
    {
        var product = Product("Pan", 4.9m, "Unit", inStock: false);

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        Assert.Equal("Agotado", cut.Find($"[data-testid='storefront-stock-{product.Id}']").TextContent.Trim());
    }

    [Fact]
    public void Description_WhenPresent_IsShownAlongsideStock()
    {
        var product = Product("Pan", 4.9m, "Unit") with { Description = "Pan casero", AvailableStock = 1 };

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        Assert.Contains("Pan casero", cut.Markup);
        Assert.Equal("Queda 1 unidad", cut.Find($"[data-testid='storefront-stock-{product.Id}']").TextContent.Trim());
    }

    [Fact]
    public void PriceLabel_WithTaxesEnabled_ShowsFinalPriceIncludingIva()
    {
        var product = Product("Yerba", 4850m, "Unit");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.TaxesEnabled, true)
            .Add(c => c.OnAddToCart, _ => { }));

        var text = cut.Find($"article[data-testid='storefront-product-{product.Id}']").TextContent;
        Assert.Contains("$5.868,50/und", text);
        Assert.DoesNotContain("$4.850,00", text);
    }

    [Fact]
    public void PriceLabel_WithTaxesDisabled_ShowsNetPrice()
    {
        var product = Product("Yerba", 4850m, "Unit");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.TaxesEnabled, false)
            .Add(c => c.OnAddToCart, _ => { }));

        Assert.Contains("$4.850,00/und", cut.Find($"article[data-testid='storefront-product-{product.Id}']").TextContent);
    }

    [Fact]
    public void AddButton_InvokesOnAddToCartWithProduct()
    {
        var product = Product("Pan", 4.9m, "Unit");
        StorefrontProductDto? received = null;

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, p => received = p));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        Assert.Same(product, received);
    }

    [Fact]
    public void OutOfStock_ShowsAgotadoBadge_AndNoAddButton()
    {
        var product = Product("Manzanas", 15.5m, "Weight", inStock: false);

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { }));

        var card = cut.Find($"article[data-testid='storefront-product-{product.Id}']");
        Assert.Contains("Agotado", card.TextContent);
        Assert.Empty(cut.FindAll($"button[data-testid='storefront-add-{product.Id}']"));
    }

    [Fact]
    public void WithHref_RendersLinkAndAddButtonAsFocusableSiblings()
    {
        var product = Product("Pan", 4.9m, "Unit");
        var href = $"/product/{product.Id}?store=mi-tienda";

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { })
            .Add(c => c.Href, href));

        var link = cut.Find($"a[data-testid='storefront-product-link-{product.Id}']");
        var addBtn = cut.Find($"button[data-testid='storefront-add-{product.Id}']");

        Assert.Equal(href, link.GetAttribute("href"));
        Assert.Equal("Ver detalle de Pan", link.GetAttribute("aria-label"));
        Assert.Same(link.ParentElement, addBtn.ParentElement);
        Assert.Null(link.QuerySelector("button"));
        Assert.Null(link.GetAttribute("tabindex"));
        Assert.Null(addBtn.GetAttribute("tabindex"));
        Assert.Equal("button", addBtn.GetAttribute("type"));
        Assert.NotNull(cut.Find($"article[data-testid='storefront-product-{product.Id}']"));
    }

    [Fact]
    public void WithoutHref_RendersBareArticle_NoAnchor()
    {
        var product = Product("Pan", 4.9m, "Unit");

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { }));

        Assert.NotNull(cut.Find($"article[data-testid='storefront-product-{product.Id}']"));
        Assert.Empty(cut.FindAll("a"));
    }

    [Fact]
    public void WithHref_AddButton_StillInvokesOnAddToCart()
    {
        var product = Product("Pan", 4.9m, "Unit");
        StorefrontProductDto? received = null;

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, p => received = p)
            .Add(c => c.Href, $"/product/{product.Id}?store=mi-tienda"));

        cut.Find($"button[data-testid='storefront-add-{product.Id}']").Click();

        Assert.Same(product, received);
    }


    [Fact]
    public void WithImages_RendersPrimaryImage_InAFullWidthMediaArea()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var product = Product("Manzanas", 15.5m, "Weight") with { Images = images };

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        var media = cut.Find($"[data-testid='storefront-product-media-{product.Id}']");
        Assert.Contains("aspect-[4/3]", media.ClassName);
        Assert.Contains("w-full", media.ClassName);
        Assert.Contains("rounded-2xl", media.ClassName);
        Assert.Contains("bg-surface-container", media.ClassName);

        var image = cut.Find($"img[data-testid='storefront-product-image-{product.Id}']");
        Assert.Equal(images[0].Url, image.GetAttribute("src"));
        Assert.Equal(product.Name, image.GetAttribute("alt"));
        Assert.Equal("lazy", image.GetAttribute("loading"));
        Assert.Null(image.GetAttribute("fetchpriority"));
        Assert.Contains("h-full", image.ClassName);
        Assert.Contains("w-full", image.ClassName);
        Assert.Contains("object-cover", image.ClassName);
        Assert.DoesNotContain(ProductEmoji.GetEmoji(product.Name, product.CategoryName), cut.Markup);
    }

    [Fact]
    public void WithHighPriority_RendersPrimaryImageEagerWithHighFetchPriority()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var product = Product("Manzanas", 15.5m, "Weight") with { Images = images };

        var cut = Render<ProductCard>(p => p
            .Add(c => c.Product, product)
            .Add(c => c.OnAddToCart, _ => { })
            .Add(c => c.HighPriority, true));

        var media = cut.Find($"[data-testid='storefront-product-media-{product.Id}']");
        Assert.Contains("aspect-[4/3]", media.ClassName);

        var image = cut.Find($"img[data-testid='storefront-product-image-{product.Id}']");
        Assert.Equal(images[0].Url, image.GetAttribute("src"));
        Assert.Equal(product.Name, image.GetAttribute("alt"));
        Assert.Equal("eager", image.GetAttribute("loading"));
        Assert.Equal("high", image.GetAttribute("fetchpriority"));
        Assert.Contains("h-full", image.ClassName);
        Assert.Contains("w-full", image.ClassName);
        Assert.Contains("object-cover", image.ClassName);
    }

    [Fact]
    public void WithoutImages_KeepsEmojiPlaceholder_InTheSameMediaArea()
    {
        var product = Product("Manzanas", 15.5m, "Weight");

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        var media = cut.Find($"[data-testid='storefront-product-media-{product.Id}']");
        Assert.Contains(ProductEmoji.GetEmoji(product.Name, product.CategoryName), media.TextContent);
        Assert.Empty(cut.FindAll($"img[data-testid='storefront-product-image-{product.Id}']"));
        Assert.Empty(cut.FindAll("img"));
    }

    [Fact]
    public void WithImages_PrefersThePrimaryFlaggedImage()
    {
        var first = ProductImageTestFixtures.MakeImage(0);
        var primary = ProductImageTestFixtures.MakeImage(1, isPrimary: true);
        var product = Product("Manzanas", 15.5m, "Weight") with { Images = [first, primary] };

        var cut = Render<ProductCard>(p => p.Add(c => c.Product, product).Add(c => c.OnAddToCart, _ => { }));

        Assert.Equal(primary.Url, cut.Find($"img[data-testid='storefront-product-image-{product.Id}']").GetAttribute("src"));
    }
}
