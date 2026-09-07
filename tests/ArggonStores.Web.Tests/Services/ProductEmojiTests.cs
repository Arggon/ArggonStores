using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Services;

public class ProductEmojiTests
{
    [Fact]
    public void NameMatch_WinsOverCategory()
    {
        // "Manzana" rule fires even when the category would map elsewhere.
        var emoji = ProductEmoji.GetEmoji("Manzana Roja", "Limpieza");

        Assert.Equal("🍎", emoji);
    }

    [Fact]
    public void CategoryOnlyMatch_FallsBackToCategoryEmoji()
    {
        // Name has no rule ("res" absent); only the category switch matches.
        var emoji = ProductEmoji.GetEmoji("Mila Especial", "Carnicería");

        Assert.Equal("🥩", emoji);
    }

    [Fact]
    public void NoMatch_ReturnsDefaultShoppingCart()
    {
        var emoji = ProductEmoji.GetEmoji("Producto Misterioso", "Rubro Desconocido");

        Assert.Equal("🛒", emoji);
    }

    [Fact]
    public void NullCategory_ReturnsDefault()
    {
        var emoji = ProductEmoji.GetEmoji("Producto Sin Reglas", null);

        Assert.Equal("🛒", emoji);
    }

    [Fact]
    public void CartItem_WithoutNameMatch_UsesCategoryFallback()
    {
        // Cart line items previously used a name-only mapping; the shared
        // catalog gives them the category fallback (accepted behavior change).
        var emoji = ProductEmoji.GetEmoji("Yerba Organica Especial", "Almacén");

        Assert.Equal("🛒", emoji);
    }

    [Fact]
    public void CartItem_WithKnownCategory_GetsCategoryEmoji()
    {
        var emoji = ProductEmoji.GetEmoji("Lavandina Extra", "Limpieza");

        Assert.Equal("🧴", emoji);
    }

    [Theory]
    [InlineData("Banana de Ecuador", "Limpieza", "🍌")]   // name synonym wins over category
    [InlineData("Palta Hass", "Limpieza", "🥑")]          // accentless name synonym
    [InlineData("Queso Daniela", "Limpieza", "🧀")]
    [InlineData("Filete de Salmón", "Limpieza", "🐟")]
    public void NameSynonyms_WinOverAnyCategory(string productName, string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Theory]
    [InlineData("Mila de Soja", "Panaderia", "🥖")]   // accentless category variant
    [InlineData("Sopa Instantanea", "LACTEOS", "🥛")] // case-insensitive category
    [InlineData("Gomitas X", "Congelados", "🧊")]
    [InlineData("Jabon Blanco", "Higiene", "🧼")]
    public void CategoryFallback_HandlesVariants(string productName, string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Fact]
    public void EmptyProductName_ReturnsDefault()
    {
        var emoji = ProductEmoji.GetEmoji("", "Rubro Desconocido");

        Assert.Equal("🛒", emoji);
    }
}
