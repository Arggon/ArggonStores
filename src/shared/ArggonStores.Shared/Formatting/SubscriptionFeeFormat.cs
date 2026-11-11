namespace ArggonStores.Shared.Formatting;

/// <summary>es-AR whole-peso fee display for subscription cards ($19.999).</summary>
public static class SubscriptionFeeFormat
{
    /// <summary>Whole pesos with "." thousands: 19999 → "$19.999". B4 floor uses "desde $349.999".</summary>
    public static string FormatWhole(decimal amountArs, bool desdePrefix = false)
    {
        var whole = decimal.Truncate(amountArs);
        if (whole < 0) whole = 0;
        var digits = ((long)whole).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var withDots = InsertDots(digits);
        return desdePrefix ? $"desde ${withDots}" : $"${withDots}";
    }

    public static string InsertDots(string digits)
    {
        if (digits.Length <= 3) return digits;
        var chars = new System.Text.StringBuilder();
        var remaining = digits.Length;
        for (var i = 0; i < digits.Length; i++)
        {
            chars.Append(digits[i]);
            remaining--;
            if (remaining > 0 && remaining % 3 == 0)
                chars.Append('.');
        }
        return chars.ToString();
    }
}
