namespace ArggonStores.Web.Services;

/// <summary>
/// Canonical product → emoji mapping for the storefront (spec product-emoji-mapping).
/// Rules live in an ordered data table: first match wins, and rule order encodes
/// specificity (e.g. "manzana" before the fruit category rule). Name and category
/// keywords match at word boundaries (whole words, tolerating a trailing plural
/// "s") with invariant, ordinal comparisons — so "pan" matches "Pan Francés" but
/// never "panceta". Priority: name rule &gt; exact category rule &gt; default 🛒.
/// </summary>
public static class ProductEmoji
{
    private const string DefaultEmoji = "🛒";

    /// <summary>
    /// Ordered emoji rules, evaluated top to bottom; the first match wins.
    /// <see cref="Keywords"/> match the product name. <see cref="CategoryKeywords"/>
    /// (empty for most rules) match the category name for the few rules that also
    /// consult it (e.g. the fruit rule). Keep both arrays lowercase-invariant:
    /// matching compares them ordinally against invariant-lowered input.
    /// </summary>
    internal static readonly (string[] Keywords, string[] CategoryKeywords, string Emoji)[] NameRules =
    [
        // Fruits and vegetables (order encodes specificity).
        (["manzana"], ["fruta"], "🍎"),
        (["naranja"], [], "🍊"),
        (["plátano", "banana"], [], "🍌"),
        (["uva"], [], "🍇"),
        (["fresa", "frutilla"], [], "🍓"),
        (["sandía"], [], "🍉"),
        (["melón"], [], "🍈"),
        (["pera"], [], "🍐"),
        (["durazno", "melocotón"], [], "🍑"),
        (["cereza"], [], "🍒"),
        (["mango"], [], "🥭"),
        (["piña", "ananá"], [], "🍍"),
        (["limón"], [], "🍋"),
        (["tomate"], [], "🍅"),
        (["aguacate", "palta"], [], "🥑"),
        (["lechuga"], [], "🥬"),
        (["brócoli", "brocoli"], [], "🥦"),
        (["zanahoria"], [], "🥕"),
        (["maíz", "choclo"], [], "🌽"),
        (["papa", "patata"], [], "🥔"),
        (["cebolla"], [], "🧅"),
        (["ajo"], [], "🧄"),
        (["pimiento", "ají"], [], "🫑"),
        (["pepino"], [], "🥒"),
        // Bakery, dairy, meat, seafood.
        (["pan"], ["panadería", "panaderia"], "🥖"),
        (["croissant"], [], "🥐"),
        (["leche"], ["lácteo", "lacteo"], "🥛"),
        (["queso"], [], "🧀"),
        (["huevo"], [], "🥚"),
        (["pollo", "gallina"], [], "🍗"),
        (["carne", "res", "vacuno"], [], "🥩"),
        (["cerdo"], [], "🥓"),
        (["pescado", "salmón"], [], "🐟"),
        (["camarón", "langostino"], [], "🦐"),
        // Pantry, drinks, sweets.
        (["arroz"], [], "🍚"),
        (["pasta", "fideo"], [], "🍝"),
        (["café", "coffee"], [], "☕"),
        (["té", "te"], [], "🍵"),
        (["jugo", "zumo"], ["bebida"], "🧃"),
        (["cerveza"], [], "🍺"),
        (["vino"], [], "🍷"),
        (["agua"], [], "💧"),
        (["chocolate"], [], "🍫"),
        (["helado"], [], "🍦"),
        (["galleta"], [], "🍪"),
        (["miel"], [], "🍯"),
    ];

    /// <summary>
    /// Exact category fallback, checked after all name rules fail. Keys are
    /// compared with <see cref="StringComparer.OrdinalIgnoreCase"/>; accentless
    /// variants are listed explicitly (ordinal-ignore-case does not fold accents).
    /// </summary>
    internal static readonly Dictionary<string, string> CategoryEmoji = new(StringComparer.OrdinalIgnoreCase)
    {
        ["carnicería"] = "🥩",
        ["carniceria"] = "🥩",
        ["verduras"] = "🥬",
        ["vegetales"] = "🥬",
        ["frutas"] = "🍎",
        ["lácteos"] = "🥛",
        ["lacteos"] = "🥛",
        ["bebidas"] = "🧃",
        ["panadería"] = "🥖",
        ["panaderia"] = "🥖",
        ["snacks"] = "🍪",
        ["golosinas"] = "🍪",
        ["congelados"] = "🧊",
        ["limpieza"] = "🧴",
        ["higiene"] = "🧼",
    };

    public static string GetEmoji(string productName, string? categoryName)
    {
        var name = productName.ToLowerInvariant();
        var category = categoryName?.Trim().ToLowerInvariant();

        foreach (var (keywords, categoryKeywords, emoji) in NameRules)
        {
            if (keywords.Any(k => ContainsWord(name, k))
                || (category is not null && categoryKeywords.Any(k => ContainsWord(category, k))))
            {
                return emoji;
            }
        }

        return category is not null && CategoryEmoji.TryGetValue(category, out var categoryEmoji)
            ? categoryEmoji
            : DefaultEmoji;
    }

    /// <summary>
    /// Word-boundary keyword search: the keyword must appear delimited by
    /// non-letter/digit characters, tolerating a trailing plural "s" (so
    /// "banana" matches "bananas" but never "panceta"). Both arguments must be
    /// lowercase-invariant; the comparison is ordinal.
    /// </summary>
    private static bool ContainsWord(string haystack, string keyword)
    {
        var start = 0;
        while (true)
        {
            var index = haystack.IndexOf(keyword, start, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            if (StartsAtWordBoundary(haystack, index) && EndsAtWordBoundary(haystack, index + keyword.Length))
            {
                return true;
            }

            start = index + 1;
        }
    }

    private static bool StartsAtWordBoundary(string haystack, int index) =>
        index == 0 || !char.IsLetterOrDigit(haystack[index - 1]);

    private static bool EndsAtWordBoundary(string haystack, int index) =>
        index >= haystack.Length
        || !char.IsLetterOrDigit(haystack[index])
        || (haystack[index] == 's' && (index + 1 >= haystack.Length || !char.IsLetterOrDigit(haystack[index + 1])));
}
