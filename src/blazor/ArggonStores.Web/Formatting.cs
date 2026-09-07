using System.Globalization;
using ArggonStores.Shared.Cart;

namespace ArggonStores.Web;

public static class Formatting
{
    public static string FormatQuantity(decimal value, string unitType)
    {
        if (unitType == "Weight")
        {
            return $"{value.ToString("0.###", CultureInfo.InvariantCulture)} kg";
        }

        return Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
    }

    public static string FormatQuantityValue(decimal value)
        => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string FormatQuantityInput(decimal value, string unitType)
        => unitType == "Weight"
            ? value.ToString("0.###", CultureInfo.InvariantCulture)
            : value.ToString("0", CultureInfo.InvariantCulture);

    /// <summary>Client-side mirror of <see cref="PosSettings.DefaultCurrencySymbol"/> (Web does not reference Domain).</summary>
    public const string DefaultCurrencySymbol = "$";

    public static string FormatMoney(decimal value)
        => FormatMoney(value, null);

    // Storefront variant (design D2): renders with the store-configured symbol
    // delivered by PublicStoreDto.CurrencySymbol; falls back to "$" when the
    // symbol is missing (cached payloads, empty server config).
    public static string FormatMoney(decimal value, string? symbol)
        => (string.IsNullOrWhiteSpace(symbol) ? DefaultCurrencySymbol : symbol) + value.ToString("N2", CultureInfo.InvariantCulture);

    public static string GetItemSummary(CartItem item)
    {
        if (item.Weight.HasValue)
        {
            return $"{FormatQuantity(item.Weight.Value, "Weight")} × {FormatMoney(item.UnitPrice)}/kg";
        }
        return $"×{FormatQuantity(item.Quantity, "Unit")} @ {FormatMoney(item.UnitPrice)}";
    }

    public static string GetUnitLabel(string unitType) => unitType switch
    {
        "Weight" => "kg",
        "Volume" => "lt",
        _ => "und"
    };
}
