using System.Globalization;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// Honest storefront stock copy (task-storefront-stock-reservation): the real available
/// quantity from StoreInventories (already net of reservations held by pending online
/// orders) instead of a generic "Disponible". es-AR copy.
/// </summary>
public static class StorefrontStockLabel
{
    public static string For(decimal available, string? unitType)
    {
        if (available <= 0)
        {
            return "Agotado";
        }

        if (unitType == "Weight")
        {
            return $"Quedan {Format(available)} kg";
        }

        if (unitType == "Volume")
        {
            return $"Quedan {Format(available)} lt";
        }

        var units = Math.Floor(available);
        if (units < 1)
        {
            return "Agotado";
        }

        return units == 1
            ? "Queda 1 unidad"
            : $"Quedan {units.ToString("0", CultureInfo.InvariantCulture)} unidades";
    }

    private static string Format(decimal value) =>
        value.ToString("0.###", CultureInfo.GetCultureInfo("es-AR"));
}
