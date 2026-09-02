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

    public static string FormatMoney(decimal value)
        => "$" + value.ToString("N2", CultureInfo.InvariantCulture);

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
