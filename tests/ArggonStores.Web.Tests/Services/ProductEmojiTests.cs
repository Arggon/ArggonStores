using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Services;

public class ProductEmojiTests
{
    [Fact]
    public void NameMatch_WinsOverCategory()
    {

        var emoji = ProductEmoji.GetEmoji("Manzana Roja", "Limpieza");

        Assert.Equal("🍎", emoji);
    }

    [Fact]
    public void CategoryOnlyMatch_FallsBackToCategoryEmoji()
    {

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
    [InlineData("Banana de Ecuador", "Limpieza", "🍌")]
    [InlineData("Palta Hass", "Limpieza", "🥑")]
    [InlineData("Queso Daniela", "Limpieza", "🧀")]
    [InlineData("Filete de Salmón", "Limpieza", "🐟")]
    public void NameSynonyms_WinOverAnyCategory(string productName, string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Theory]
    [InlineData("Mila de Soja", "Panaderia", "🥖")]
    [InlineData("Sopa Instantanea", "LACTEOS", "🥛")]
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



    [Theory]
    [InlineData("Panceta Ahumada", "Carnicería", "🥩")]
    [InlineData("Panela Integral", null, "🛒")]
    [InlineData("Papaya Fermín", null, "🛒")]
    [InlineData("Reserva de Cabernet", null, "🛒")]
    [InlineData("Ajonjolí Tostado", null, "🛒")]
    [InlineData("Lechería Don Juan", null, "🛒")]
    [InlineData("Teléfono Satelital", null, "🛒")]
    public void Keywords_DoNotMatchInsideLargerWords(string productName, string? category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Theory]
    [InlineData("Pan de Molde", null, "🥖")]
    [InlineData("Solomillo de Res", null, "🥩")]
    [InlineData("Té Verde", null, "🍵")]
    [InlineData("Te Verde", null, "🍵")]
    [InlineData("Manzanas Rojas", null, "🍎")]
    [InlineData("Uvas Sin Semillas", null, "🍇")]
    [InlineData("Papas Prebiológicas", null, "🥔")]
    [InlineData("Peras de Agua", null, "🍐")]
    [InlineData("Naranjas de Zumo", null, "🍊")]
    public void Keywords_MatchAtWordBoundaries(string productName, string? category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Fact]
    public void Category_WithSurroundingWhitespace_IsTrimmedBeforeFallback()
    {

        var emoji = ProductEmoji.GetEmoji("Desinfectante Multiuso", "  Limpieza  ");

        Assert.Equal("🧴", emoji);
    }



    [Theory]
    [InlineData("Milk Chocolate 100g", "Snacks", "🍫")]
    [InlineData("Dark Chocolate 100g", "Snacks", "🍫")]
    [InlineData("Bananas", "Fruits", "🍌")]
    [InlineData("Croissants 4-pack", "Bakery", "🥐")]
    [InlineData("Whole Milk 1L", "Milk", "🛒")]
    [InlineData("Orange Juice 1L", "Juices", "🛒")]
    [InlineData("Baguette", "Bakery", "🛒")]
    [InlineData("Ground Beef", "Meat & Seafood", "🛒")]
    [InlineData("Strawberry Yogurt 150g", "Yogurt", "🛒")]
    [InlineData("Tortilla Chips 250g", "Snacks", "🍪")]
    public void SeededCatalogProducts_ResolveDeterministically(string productName, string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }



    public static TheoryData<string, string> EveryNameKeyword()
    {
        var data = new TheoryData<string, string>();
        foreach (var rule in ProductEmoji.NameRules)
        {
            foreach (var keyword in rule.Keywords)
            {
                data.Add(keyword, rule.Emoji);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryNameKeyword))]
    public void EveryNameKeyword_ResolvesToItsRuleEmoji(string keyword, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(keyword, null);

        Assert.Equal(expected, emoji);
    }

    public static TheoryData<string, string> EveryRuleCategoryKeyword()
    {
        var data = new TheoryData<string, string>();
        foreach (var rule in ProductEmoji.NameRules)
        {
            foreach (var keyword in rule.CategoryKeywords)
            {
                data.Add(keyword, rule.Emoji);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryRuleCategoryKeyword))]
    public void EveryRuleCategoryKeyword_ResolvesToItsRuleEmoji(string keyword, string expected)
    {
        var emoji = ProductEmoji.GetEmoji("Producto Sin Reglas", keyword);

        Assert.Equal(expected, emoji);
    }

    public static TheoryData<string, string> EveryCategoryFallbackEntry()
    {
        var data = new TheoryData<string, string>();
        foreach (var (category, emoji) in ProductEmoji.CategoryEmoji)
        {
            data.Add(category, emoji);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryCategoryFallbackEntry))]
    public void EveryCategoryFallbackEntry_ResolvesToItsEmoji(string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji("Producto Sin Reglas", category);

        Assert.Equal(expected, emoji);
    }



    [Fact]
    public void NameRules_AreWellFormed()
    {
        Assert.NotEmpty(ProductEmoji.NameRules);
        Assert.All(ProductEmoji.NameRules, rule =>
        {
            Assert.NotEmpty(rule.Keywords);
            Assert.NotEmpty(rule.Emoji);
        });
    }

    [Fact]
    public void NameRules_KeywordsAreLowerInvariantAndUnique()
    {
        var keywords = ProductEmoji.NameRules.SelectMany(r => r.Keywords).ToArray();
        Assert.All(keywords, keyword => Assert.Equal(keyword, keyword.ToLowerInvariant()));
        Assert.Equal(keywords.Length, keywords.Distinct().Count());

        var categoryKeywords = ProductEmoji.NameRules.SelectMany(r => r.CategoryKeywords).ToArray();
        Assert.All(categoryKeywords, keyword => Assert.Equal(keyword, keyword.ToLowerInvariant()));
        Assert.Equal(categoryKeywords.Length, categoryKeywords.Distinct().Count());
    }

    [Fact]
    public void CategoryFallback_EntriesAreWellFormed()
    {
        Assert.NotEmpty(ProductEmoji.CategoryEmoji);
        Assert.All(ProductEmoji.CategoryEmoji, entry =>
        {
            Assert.NotEmpty(entry.Key);
            Assert.NotEmpty(entry.Value);
        });
    }
}
