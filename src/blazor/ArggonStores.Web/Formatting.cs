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





















    public static bool TryParseNumberInput(string? text, out decimal value)
        => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);





    public static bool TryParseQuantityInput(string? text, out decimal value)
        => TryParseNumberInput(text, out value);

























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













    public static string FormatNumberInput(decimal value)
        => value.ToString("0.############################", CultureInfo.InvariantCulture);














    public static string FormatTaxRatePercent(decimal fraction)
        => TaxRateSemantics.PercentFromFraction(fraction).ToString("0.###", CultureInfo.InvariantCulture);


    public const string DefaultCurrencySymbol = "$";

    public static string FormatMoney(decimal value)
        => FormatMoney(value, null);






    public static readonly NumberFormatInfo DisplayNumberFormat = CreateDisplayNumberFormat();

    private static NumberFormatInfo CreateDisplayNumberFormat()
    {
        var nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        nfi.NumberDecimalSeparator = ",";
        nfi.NumberGroupSeparator = ".";
        return NumberFormatInfo.ReadOnly(nfi);
    }








    public static string FormatTurnoverRate(decimal value)
        => value.ToString("0.0", DisplayNumberFormat);
















    public static string FormatTurnoverChange(decimal change)
        => change.ToString("+0.0;-0.0;0.0", DisplayNumberFormat);









    public static string FormatSharePercent(decimal share)
        => share.ToString("0.0", DisplayNumberFormat);









    public static string FormatCompactUnits(decimal value)
    {
        if (value >= 1000000) return $"{(value / 1000000).ToString("0.#", DisplayNumberFormat)}m";
        if (value >= 1000) return $"{(value / 1000).ToString("0.#", DisplayNumberFormat)}k";
        return value.ToString("0.#", DisplayNumberFormat);
    }
















    public static string FormatSvgNumber(double value)
        => value.ToString(CultureInfo.InvariantCulture);




    public static string FormatMoney(decimal value, string? symbol)
        => ArggonStores.Shared.Formatting.MoneyFormat.Format(value, symbol);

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
