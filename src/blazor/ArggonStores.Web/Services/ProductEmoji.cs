namespace ArggonStores.Web.Services;

/// <summary>
/// Canonical product → emoji mapping for the storefront (spec product-emoji-mapping).
/// Consolidates the previously duplicated per-component rules; priority:
/// name match > category match > default 🛒. Rule order encodes specificity
/// (e.g. "manzana" before the fruit category), so keep the chain order.
/// </summary>
public static class ProductEmoji
{
    public static string GetEmoji(string productName, string? categoryName)
    {
        var name = productName.ToLowerInvariant();
        var category = categoryName?.ToLowerInvariant() ?? "";

        if (name.Contains("manzana") || category.Contains("fruta")) return "🍎";
        if (name.Contains("naranja")) return "🍊";
        if (name.Contains("plátano") || name.Contains("banana")) return "🍌";
        if (name.Contains("uva")) return "🍇";
        if (name.Contains("fresa") || name.Contains("frutilla")) return "🍓";
        if (name.Contains("sandía")) return "🍉";
        if (name.Contains("melón")) return "🍈";
        if (name.Contains("pera")) return "🍐";
        if (name.Contains("durazno") || name.Contains("melocotón")) return "🍑";
        if (name.Contains("cereza")) return "🍒";
        if (name.Contains("mango")) return "🥭";
        if (name.Contains("piña") || name.Contains("ananá")) return "🍍";
        if (name.Contains("limón")) return "🍋";
        if (name.Contains("tomate")) return "🍅";
        if (name.Contains("aguacate") || name.Contains("palta")) return "🥑";
        if (name.Contains("lechuga")) return "🥬";
        if (name.Contains("brócoli") || name.Contains("brocoli")) return "🥦";
        if (name.Contains("zanahoria")) return "🥕";
        if (name.Contains("maíz") || name.Contains("choclo")) return "🌽";
        if (name.Contains("papa") || name.Contains("patata")) return "🥔";
        if (name.Contains("cebolla")) return "🧅";
        if (name.Contains("ajo")) return "🧄";
        if (name.Contains("pimiento") || name.Contains("ají")) return "🫑";
        if (name.Contains("pepino")) return "🥒";
        if (name.Contains("pan") || category.Contains("panadería") || category.Contains("panaderia")) return "🥖";
        if (name.Contains("croissant")) return "🥐";
        if (name.Contains("leche") || category.Contains("lácteo") || category.Contains("lacteo")) return "🥛";
        if (name.Contains("queso")) return "🧀";
        if (name.Contains("huevo")) return "🥚";
        if (name.Contains("pollo") || name.Contains("gallina")) return "🍗";
        if (name.Contains("carne") || name.Contains("res") || name.Contains("vacuno")) return "🥩";
        if (name.Contains("cerdo")) return "🥓";
        if (name.Contains("pescado") || name.Contains("salmón")) return "🐟";
        if (name.Contains("camarón") || name.Contains("langostino")) return "🦐";
        if (name.Contains("arroz")) return "🍚";
        if (name.Contains("pasta") || name.Contains("fideo")) return "🍝";
        if (name.Contains("café") || name.Contains("coffee")) return "☕";
        if (name.Contains("té") || name.Contains("te ")) return "🍵";
        if (name.Contains("jugo") || name.Contains("zumo") || category.Contains("bebida")) return "🧃";
        if (name.Contains("cerveza")) return "🍺";
        if (name.Contains("vino")) return "🍷";
        if (name.Contains("agua")) return "💧";
        if (name.Contains("chocolate")) return "🍫";
        if (name.Contains("helado")) return "🍦";
        if (name.Contains("galleta")) return "🍪";
        if (name.Contains("miel")) return "🍯";

        return category switch
        {
            "carnicería" or "carniceria" => "🥩",
            "verduras" or "vegetales" => "🥬",
            "frutas" => "🍎",
            "lácteos" or "lacteos" => "🥛",
            "bebidas" => "🧃",
            "panadería" or "panaderia" => "🥖",
            "snacks" or "golosinas" => "🍪",
            "congelados" => "🧊",
            "limpieza" => "🧴",
            "higiene" => "🧼",
            _ => "🛒"
        };
    }
}
