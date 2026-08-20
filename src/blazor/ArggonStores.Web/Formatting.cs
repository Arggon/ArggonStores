using System.Globalization;

namespace ArggonStores.Web;

public static class Formatting
{
    public static string FormatQuantity(decimal value, string unitType)
    {
        if (unitType == "Weight")
        {
            var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            return $"{rounded.ToString("0.#", CultureInfo.InvariantCulture)} kg";
        }

        return Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
    }
}
