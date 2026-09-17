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
        // Name has no rule ("res" absent); only the category table matches.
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

    // ── Word-boundary matching (task-issue-74) ────────────────────────────────

    [Theory]
    [InlineData("Panceta Ahumada", "Carnicería", "🥩")]  // "pan" no longer matches "panceta"
    [InlineData("Panela Integral", null, "🛒")]          // nor "panela"
    [InlineData("Papaya Fermín", null, "🛒")]            // "papa" no longer matches "papaya"
    [InlineData("Reserva de Cabernet", null, "🛒")]      // "res" no longer matches "reserva"
    [InlineData("Ajonjolí Tostado", null, "🛒")]         // "ajo" no longer matches "ajonjolí"
    [InlineData("Lechería Don Juan", null, "🛒")]        // "leche" no longer matches "lechería"
    [InlineData("Teléfono Satelital", null, "🛒")]       // "té"/"te" no longer matches "teléfono"
    public void Keywords_DoNotMatchInsideLargerWords(string productName, string? category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    [Theory]
    [InlineData("Pan de Molde", null, "🥖")]             // whole word still matches
    [InlineData("Solomillo de Res", null, "🥩")]         // short keyword as last word
    [InlineData("Té Verde", null, "🍵")]
    [InlineData("Te Verde", null, "🍵")]                 // accentless; replaces the old "te " hack
    [InlineData("Manzanas Rojas", null, "🍎")]           // plural whole word stays matched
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
        // Categories were not trimmed before; " Limpieza " fell through to 🛒.
        var emoji = ProductEmoji.GetEmoji("Desinfectante Multiuso", "  Limpieza  ");

        Assert.Equal("🧴", emoji);
    }

    // ── Seeded catalog pins (DataSeeder names; English catalog, Spanish rules) ─

    [Theory]
    [InlineData("Milk Chocolate 100g", "Snacks", "🍫")]     // name rule fires
    [InlineData("Dark Chocolate 100g", "Snacks", "🍫")]
    [InlineData("Bananas", "Fruits", "🍌")]                 // plural-tolerant boundary keeps 🍌
    [InlineData("Croissants 4-pack", "Bakery", "🥐")]
    [InlineData("Whole Milk 1L", "Milk", "🛒")]             // no Spanish rule → honest default
    [InlineData("Orange Juice 1L", "Juices", "🛒")]
    [InlineData("Baguette", "Bakery", "🛒")]
    [InlineData("Ground Beef", "Meat & Seafood", "🛒")]
    [InlineData("Strawberry Yogurt 150g", "Yogurt", "🛒")]
    [InlineData("Tortilla Chips 250g", "Snacks", "🍪")]     // English "Snacks" hits the category fallback
    public void SeededCatalogProducts_ResolveDeterministically(string productName, string category, string expected)
    {
        var emoji = ProductEmoji.GetEmoji(productName, category);

        Assert.Equal(expected, emoji);
    }

    // ── Table-driven coverage: every rule keyword resolves through GetEmoji ────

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

    // ── Table integrity: keep the data safe to extend ──────────────────────────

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
