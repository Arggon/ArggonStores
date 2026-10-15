using System.Globalization;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Products;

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
    /// Parses a typed cash amount from a text money input, whose separator the cashier's keyboard
    /// may write as either "." or ",": "10.5" and "10,5" both mean 10.5 under any browser or
    /// cashier locale.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The checkout cash step keeps a text input whose grammar the POS itself owns, because a
    /// number input cannot carry this contract: Chromium silently discards a comma typed into
    /// <c>type="number"</c>, so "10,5" becomes the DOM value "105" — the same 10x over-tender the
    /// cash field must prevent (bug-checkout-payment-text-money-culture), and unlike the number-input
    /// call sites there is no DOM canonicalization to lean on.
    /// </para>
    /// <para>
    /// Accepted (locale-neutral): digits with at most one "." or "," — the separator is always the
    /// decimal point — and at most two fraction digits, matching the cents precision the domain
    /// rounds money to (<c>Money.Round</c>, <c>numeric(18,2)</c>). A trailing separator is a
    /// transient typing state: "10." and "10," mean 10. Rejected so the caller can show a visible
    /// error and block the sale: empty text, letters, signs, exponents, inner whitespace, more than
    /// two fraction digits, and any thousands-grouped or mixed form ("1.234,56", "1,200.50",
    /// "1.500", "1.2.3") — grouping is never interpreted, and the ambiguous three-digit tail is
    /// refused instead of being guessed as 1500 or 1.5.
    /// </para>
    /// </remarks>
    public static bool TryParseMoneyInput(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        var separatorSeen = false;
        var fractionDigits = 0;
        var digitCount = 0;
        foreach (var c in trimmed)
        {
            if (char.IsAsciiDigit(c))
            {
                digitCount++;
                if (separatorSeen)
                {
                    fractionDigits++;
                }
            }
            else if (c is '.' or ',')
            {
                // A second "." or "," is a grouped or mixed form, never a decimal.
                if (separatorSeen)
                {
                    return false;
                }

                separatorSeen = true;
            }
            else
            {
                return false;
            }
        }

        if (digitCount == 0 || fractionDigits > 2)
        {
            return false;
        }

        var parseText = separatorSeen ? trimmed.TrimEnd('.', ',') : trimmed;
        return decimal.TryParse(
            parseText.Replace(',', '.'),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value);
    }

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

    /// <summary>
    /// Formats a stored tax-rate fraction (0.21) as its display percentage label
    /// ("21"): invariant culture, at most three fraction digits ("0.###") — the
    /// display convention every tax-rate label renders by
    /// (<c>StorefrontCartAside.FormatRate</c> carries the same rule inline).
    /// </summary>
    /// <remarks>
    /// Display labels must never render through <see cref="FormatNumberInput"/>,
    /// the number-input <c>value</c> contract that keeps the raw stored scale —
    /// a legacy rate like 10.123456 displayed "IVA 1012.3456%" on the inventory
    /// chip instead of the display-formatted "IVA 1012.346%"
    /// (bug-inventory-tax-chip-uses-input-formatter-as-display-text).
    /// </remarks>
    public static string FormatTaxRatePercent(decimal fraction)
        => TaxRateSemantics.PercentFromFraction(fraction).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Client-side mirror of <see cref="PosSettings.DefaultCurrencySymbol"/> (Web does not reference Domain).</summary>
    public const string DefaultCurrencySymbol = "$";

    public static string FormatMoney(decimal value)
        => FormatMoney(value, null);

    /// <summary>
    /// Argentine display separators for dashboard numbers ("3,5", "+0,4%", "4,8k"):
    /// "," decimal, "." grouping, pinned explicitly so the output never depends on the
    /// host culture (WASM may run without ICU data). Display-only; inputs stay invariant.
    /// </summary>
    public static readonly NumberFormatInfo DisplayNumberFormat = CreateDisplayNumberFormat();

    private static NumberFormatInfo CreateDisplayNumberFormat()
    {
        var nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        nfi.NumberDecimalSeparator = ",";
        nfi.NumberGroupSeparator = ".";
        return NumberFormatInfo.ReadOnly(nfi);
    }

    /// <summary>
    /// Formats the dashboard rotation (turnover) value with the page's one
    /// documented rounding rule (task-dashboard-hardcoded-metric-badge):
    /// invariant culture, exactly one fraction digit ("0.0"), the same
    /// precision its change badge renders, so a value never shows "3,5" next
    /// to a change reading "3.25%".
    /// </summary>
    public static string FormatTurnoverRate(decimal value)
        => value.ToString("0.0", DisplayNumberFormat);

    /// <summary>
    /// Formats the dashboard rotation change badge under the same rounding rule
    /// as <see cref="FormatTurnoverRate"/> — invariant culture, exactly one
    /// fraction digit — plus a sign for direction: "+" for positive changes,
    /// "-" is carried by the format itself. The raw decimal is never
    /// interpolated, so the badge can no longer surface the API's full
    /// two-decimal value (the mixed "0.0 / +0.04%" reading from QA triage).
    /// </summary>
    /// <remarks>
    /// Zero — including a nonzero change that rounds to zero at display
    /// precision (e.g. +0.04) — renders unsigned ("0.0"), since the shown
    /// number claims no direction. Callers must therefore read the trend off
    /// the returned sign, not off the raw value, to keep any arrow in sync
    /// with the number next to it.
    /// </remarks>
    public static string FormatTurnoverChange(decimal change)
        => change.ToString("+0.0;-0.0;0.0", DisplayNumberFormat);

    /// <summary>
    /// Formats a chart legend percent share (DonutChart's per-category stock
    /// share) with the page's one documented culture rule
    /// (task-donutchart-culture-format): invariant culture, exactly one
    /// fraction digit ("0.0") — the same rule <see cref="FormatTurnoverRate"/>
    /// renders the rotation value by, so the chart never shows "60,0%" next to
    /// the page's invariant "3.5" under a comma-decimal locale.
    /// </summary>
    public static string FormatSharePercent(decimal share)
        => share.ToString("0.0", DisplayNumberFormat);

    /// <summary>
    /// Formats a stock-unit total for the donut chart's center label, compactly:
    /// "1.2m" from a million, "12.3k" from a thousand, otherwise the raw value
    /// with at most one fraction digit ("0.#") — invariant culture
    /// (task-donutchart-culture-format), matching every other numeric label on
    /// the dashboard page. The magnitude thresholds and abbreviations carry
    /// over unchanged from the component's former inline formatter.
    /// </summary>
    public static string FormatCompactUnits(decimal value)
    {
        if (value >= 1000000) return $"{(value / 1000000).ToString("0.#", DisplayNumberFormat)}m";
        if (value >= 1000) return $"{(value / 1000).ToString("0.#", DisplayNumberFormat)}k";
        return value.ToString("0.#", DisplayNumberFormat);
    }

    /// <summary>
    /// Formats an SVG geometry number (the donut chart's dasharray/dashoffset)
    /// for an attribute value: invariant culture, shortest round-trippable
    /// form.
    /// </summary>
    /// <remarks>
    /// Interpolating a double into a string renders with the current culture —
    /// under es-AR a dasharray built as <c>$"{dash} {gap}"</c> becomes
    /// "123,45 452,38", which the SVG parser reads as three dash values and
    /// corrupts the segments. Display labels go through the dedicated
    /// <c>Format*</c> helpers; geometry goes through here. Blazor's
    /// invariant rendering of non-string attribute values already covered the
    /// raw <c>double</c> bindings — emitting the string explicitly keeps that
    /// guarantee testable instead of incidental.
    /// </remarks>
    public static string FormatSvgNumber(double value)
        => value.ToString(CultureInfo.InvariantCulture);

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
