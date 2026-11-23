using System.Globalization;

namespace ArggonStores.Application.Billing.Monotributo;


public static class MonotributoArsFormat
{
    private static readonly CultureInfo EsAr = CultureInfo.GetCultureInfo("es-AR");

    public static string Format(decimal amountArs)
    {

        var rounded = decimal.Round(amountArs, 2, MidpointRounding.AwayFromZero);
        return "$" + rounded.ToString("#,0.00", EsAr);
    }
}
