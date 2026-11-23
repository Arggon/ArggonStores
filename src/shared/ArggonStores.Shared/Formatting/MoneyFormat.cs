using System.Globalization;

namespace ArggonStores.Shared.Formatting;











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


    public static string Amount(decimal value) => value.ToString("N2", NumberFormat);


    public static string Format(decimal value, string? symbol = null)
    {
        var s = string.IsNullOrWhiteSpace(symbol) ? DefaultSymbol : symbol;
        return value < 0 ? "-" + s + Amount(-value) : s + Amount(value);
    }


    public static string FormatSigned(decimal value, string? symbol = null)
        => value > 0 ? "+" + Format(value, symbol) : Format(value, symbol);
}
