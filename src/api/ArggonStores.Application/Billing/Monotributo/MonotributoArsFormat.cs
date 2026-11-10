using System.Globalization;

namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>ARS display as <c>$20.000,00</c> (es-AR, exact decimal — never float).</summary>
public static class MonotributoArsFormat
{
    private static readonly CultureInfo EsAr = CultureInfo.GetCultureInfo("es-AR");

    public static string Format(decimal amountArs)
    {
        // Force two fractional digits; group with '.' and decimal with ',' (es-AR NumberFormat).
        var rounded = decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero);
        return "$" + rounded.ToString("#,0.00", EsAr);
    }
}
