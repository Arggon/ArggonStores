namespace ArggonStores.Web.Services;









public static class ProductEmoji
{
    private const string DefaultEmoji = "🛒";








    internal static readonly (string[] Keywords, string[] CategoryKeywords, string Emoji)[] NameRules =
    [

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
