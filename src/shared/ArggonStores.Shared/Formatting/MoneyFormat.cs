using System.Globalization;

namespace ArggonStores.Shared.Formatting;

/// <summary>
/// The single money display format for the whole app: Argentine pesos style,
/// "." thousands separator and "," decimal separator ("$20.000,00").
/// </summary>
/// <remarks>
/// The separators are pinned explicitly instead of relying on
/// <c>CultureInfo("es-AR")</c>, so output is identical on the server, in tests and in
/// Blazor WebAssembly (which may run with invariant globalization and no ICU data).
/// This is display-only: input parsing stays invariant (see the Web number-input helpers).
/// </remarks>
public static class MoneyFormat
{
    public const string DefaultSymbol = "$";

    public static readonly NumberFormatInfo NumberFormat = CreateNumberFormat();

    private static NumberFormatInfo CreateNumberFormat()
    {
        var nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        nfi.NumberGroupSeparator = ".";
        nfi.NumberDecimalSeparator = ",";
        nfi.NumberGroupSizes = new[] { 3 };
        nfi.NegativeSign = "-";
        return NumberFormatInfo.ReadOnly(nfi);
    }

    /// <summary>"20000" → "20.000,00" (no symbol).</summary>
    public static string Amount(decimal value) => value.ToString("N2", NumberFormat);

    /// <summary>"20000" → "$20.000,00"; negatives render as "-$1.234,50".</summary>
    public static string Format(decimal value, string? symbol = null)
    {
        var s = string.IsNullOrWhiteSpace(symbol) ? DefaultSymbol : symbol;
        return value < 0 ? "-" + s + Amount(-value) : s + Amount(value);
    }

    /// <summary>Signed form for differences: "+$1.000,00" / "-$1.000,00" / "$0,00".</summary>
    public static string FormatSigned(decimal value, string? symbol = null)
        => value > 0 ? "+" + Format(value, symbol) : Format(value, symbol);
}
