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

    /// <summary>
    /// Parses the committed text of an HTML number input (<c>type="number"</c>) into a decimal —
    /// the shared contract for every money, stock and quantity field.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The DOM <c>value</c> of a number input is always a canonical valid floating-point number:
    /// the browser localizes only the *displayed* text and serializes the value with "." as the
    /// decimal separator, whatever the browser locale. Parsing must therefore be invariant —
    /// a culture-sensitive <c>decimal.TryParse</c> reads "2.5" as 25 and "10.5" as 105 under a
    /// comma-decimal locale (es-AR), which is bug-cart-quantity-culture-parse for quantities and
    /// bug-decimal-culture-bind-trap-money-inputs for money/stock entry.
    /// </para>
    /// <para>
    /// <see cref="NumberStyles.Float"/> matches the HTML grammar (sign, decimal point, exponent;
    /// no thousands separators), so ambiguous text such as the comma-grouped "1,5" is rejected
    /// instead of being silently reinterpreted as 15 (invariant <see cref="NumberStyles.Number"/>)
    /// or 1.5 (comma-decimal culture). Callers surface the rejection visibly instead of guessing.
    /// </para>
    /// </remarks>
    public static bool TryParseNumberInput(string? text, out decimal value)
        => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Quantity-named alias of <see cref="TryParseNumberInput"/>, kept for the call sites
    /// introduced with bug-cart-quantity-culture-parse (PR #500): one grammar, one implementation.
    /// </summary>
    public static bool TryParseQuantityInput(string? text, out decimal value)
        => TryParseNumberInput(text, out value);

    /// <summary>
    /// Formats a decimal for the <c>value</c> attribute of an HTML number input (and any boxed
    /// decimal attribute such as <c>step</c>/<c>min</c>/<c>max</c>): invariant, no thousands
    /// separators, trailing zeros trimmed.
    /// </summary>
    /// <remarks>
    /// Blazor renders a boxed decimal attribute with the current culture, so under a
    /// comma-decimal browser locale a bound <c>value</c>/<c>step</c> would be the invalid
    /// "10,5"/"0,01" and the browser would blank or ignore it
    /// (bug-decimal-culture-bind-trap-money-inputs). Number inputs therefore render their
    /// values through this helper instead of a raw decimal binding.
    /// </remarks>
    public static string FormatNumberInput(decimal value)
        => value.ToString("0.############################", CultureInfo.InvariantCulture);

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
