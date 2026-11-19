using ArggonStores.Web.Components;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Shared product-image carousel (spec-product-images-147): primary/first image on
/// open, previous/next navigation with a counter, clickable thumbnails, no controls
/// for a single image, host fallback for an empty set, and an index reset when the
/// image set changes. Selectors are the component's stable data-testid contract.
/// </summary>
public class ProductImageCarouselTest : BunitContext
{
    private const string ProductName = "Manzanas";

    private IRenderedComponent<ProductImageCarousel> RenderCarousel(
        IReadOnlyList<ProductImageDto> images,
        string alt = ProductName) =>
        Render<ProductImageCarousel>(p => p
            .Add(c => c.Images, images)
            .Add(c => c.Alt, alt));

    private static string ImageSource(IRenderedComponent<ProductImageCarousel> cut) =>
        cut.Find("[data-testid='product-carousel-image']").GetAttribute("src")!;

    [Fact]
    public void MultipleImages_ShowsFirstImage_CounterAndControls()
    {
        var images = ProductImageTestFixtures.MakeImages(3);

        var cut = RenderCarousel(images);

        Assert.Equal(images[0].Url, ImageSource(cut));
        Assert.Equal("1 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.NotNull(cut.Find("[data-testid='product-carousel-prev']"));
        Assert.NotNull(cut.Find("[data-testid='product-carousel-next']"));
        Assert.Equal(3, cut.FindAll("button[data-testid^='product-carousel-thumb-']").Count);
        // Cannot go before the first image.
        Assert.True(cut.Find("[data-testid='product-carousel-prev']").HasAttribute("disabled"));
        Assert.False(cut.Find("[data-testid='product-carousel-next']").HasAttribute("disabled"));
    }

    [Fact]
    public void Next_AdvancesImageAndCounter_AndLocksAtLastImage()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var cut = RenderCarousel(images);

        cut.Find("[data-testid='product-carousel-next']").Click();
        Assert.Equal(images[1].Url, ImageSource(cut));
        Assert.Equal("2 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());

        cut.Find("[data-testid='product-carousel-next']").Click();
        Assert.Equal(images[2].Url, ImageSource(cut));
        Assert.Equal("3 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.True(cut.Find("[data-testid='product-carousel-next']").HasAttribute("disabled"));
        Assert.False(cut.Find("[data-testid='product-carousel-prev']").HasAttribute("disabled"));
    }

    [Fact]
    public void Previous_ReturnsToEarlierImage()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var cut = RenderCarousel(images);

        cut.Find("[data-testid='product-carousel-next']").Click();
        cut.Find("[data-testid='product-carousel-prev']").Click();

        Assert.Equal(images[0].Url, ImageSource(cut));
        Assert.Equal("1 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.True(cut.Find("[data-testid='product-carousel-prev']").HasAttribute("disabled"));
    }

    [Fact]
    public void Thumbnail_ClickSwitchesImage_AndMarksCurrentThumbnail()
    {
        var images = ProductImageTestFixtures.MakeImages(3);
        var cut = RenderCarousel(images);

        cut.Find("[data-testid='product-carousel-thumb-2']").Click();

        Assert.Equal(images[2].Url, ImageSource(cut));
        Assert.Equal("3 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.Equal("true", cut.Find("[data-testid='product-carousel-thumb-2']").GetAttribute("aria-current"));
        Assert.Null(cut.Find("[data-testid='product-carousel-thumb-0']").GetAttribute("aria-current"));
    }

    [Fact]
    public void SingleImage_RendersWithoutNavigationControls()
    {
        var images = ProductImageTestFixtures.MakeImages(1);

        var cut = RenderCarousel(images);

        Assert.Equal(images[0].Url, ImageSource(cut));
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-prev']"));
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-next']"));
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-counter']"));
        Assert.Empty(cut.FindAll("button[data-testid^='product-carousel-thumb-']"));
    }

    [Fact]
    public void NoImages_RendersHostFallback_InsteadOfImage()
    {
        var cut = Render<ProductImageCarousel>(p => p
            .Add(c => c.Images, [])
            .Add(c => c.Alt, ProductName)
            .Add(c => c.Fallback, (RenderFragment)(builder =>
            {
                builder.OpenElement(0, "span");
                builder.AddAttribute(1, "data-testid", "carousel-fallback");
                builder.AddContent(2, "🍎");
                builder.CloseElement();
            })));

        Assert.Equal("🍎", cut.Find("[data-testid='carousel-fallback']").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-image']"));
        Assert.Empty(cut.FindAll("[data-testid='product-carousel-counter']"));
    }

    [Fact]
    public void PrimaryFlaggedImage_IsDisplayedInitially()
    {
        // Tolerant of a set whose primary flag is not on the first entry: the flagged
        // image is what the carousel opens with.
        var first = ProductImageTestFixtures.MakeImage(0);
        var primary = ProductImageTestFixtures.MakeImage(1, isPrimary: true);
        var third = ProductImageTestFixtures.MakeImage(2);

        var cut = RenderCarousel([first, primary, third]);

        Assert.Equal(primary.Url, ImageSource(cut));
        Assert.Equal("2 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
    }

    [Fact]
    public void ImageSetChange_ResetsToFirstImage()
    {
        var cut = RenderCarousel(ProductImageTestFixtures.MakeImages(3));
        cut.Find("[data-testid='product-carousel-next']").Click();
        Assert.Equal("2 / 3", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());

        var replacement = ProductImageTestFixtures.MakeImages(2);
        cut.Render(p => p.Add(c => c.Images, replacement));

        Assert.Equal(replacement[0].Url, ImageSource(cut));
        Assert.Equal("1 / 2", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
    }

    [Fact]
    public void Render_ExposesGroupSemanticsAndDescriptiveAltText()
    {
        var images = ProductImageTestFixtures.MakeImages(2);
        var cut = RenderCarousel(images);

        var group = cut.Find("[data-testid='product-carousel']");
        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Equal("Imágenes de Manzanas", group.GetAttribute("aria-label"));
        Assert.Equal("Manzanas — imagen 1 de 2", cut.Find("[data-testid='product-carousel-image']").GetAttribute("alt"));
        Assert.Equal("Imagen anterior", cut.Find("[data-testid='product-carousel-prev']").GetAttribute("aria-label"));
        Assert.Equal("Imagen siguiente", cut.Find("[data-testid='product-carousel-next']").GetAttribute("aria-label"));

        cut.Find("[data-testid='product-carousel-next']").Click();
        Assert.Equal("Manzanas — imagen 2 de 2", cut.Find("[data-testid='product-carousel-image']").GetAttribute("alt"));
    }

    [Fact]
    public void CompactLayout_KeepsControlsUsable_InSmallBoxes()
    {
        // The POS modal's compact header is 256x128: eight regular-size thumbnails
        // would overflow it and cover the previous/next targets. The compact layout
        // shrinks the thumbnails, scrolls the strip horizontally and moves the counter
        // to the top edge so the image band and the navigation stay clear.
        var images = ProductImageTestFixtures.MakeImages(ProductImageRules.MaxImagesPerProduct);

        var cut = Render<ProductImageCarousel>(p => p
            .Add(c => c.Images, images)
            .Add(c => c.Alt, ProductName)
            .Add(c => c.Compact, true));

        Assert.Equal("1 / 8", cut.Find("[data-testid='product-carousel-counter']").TextContent.Trim());
        Assert.Contains("top-1", cut.Find("[data-testid='product-carousel-counter']").ClassName);
        Assert.Contains("h-7", cut.Find("[data-testid='product-carousel-prev']").ClassName);
        Assert.Contains("h-7", cut.Find("[data-testid='product-carousel-next']").ClassName);

        var thumbStrip = cut.Find("[data-testid='product-carousel-thumb-0']").ParentElement!;
        Assert.Contains("overflow-x-auto", thumbStrip.ClassName);
        Assert.Equal(ProductImageRules.MaxImagesPerProduct, thumbStrip.QuerySelectorAll("button").Length);
        Assert.Contains("h-7", cut.Find("[data-testid='product-carousel-thumb-0']").ClassName);

        // Navigation still works with the compact overlay.
        cut.Find("[data-testid='product-carousel-next']").Click();
        Assert.Equal(images[1].Url, ImageSource(cut));
    }
}
