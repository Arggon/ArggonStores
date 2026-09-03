using System.Globalization;
using ArggonStores.Domain.Configuration;

namespace ArggonStores.Application.Stores;

/// <summary>
/// Locale-independent money formatting for receipts. Amounts are always rendered
/// with the invariant culture ("N2") regardless of the host/server culture, so a
/// comma-decimal environment can never change "$1,234.56" into "$1.234,56".
/// </summary>
public static class ReceiptFormatting
{
    public static string FormatMoney(decimal amount, string currencySymbol)
    {
        var symbol = string.IsNullOrWhiteSpace(currencySymbol)
            ? PosSettings.DefaultCurrencySymbol
            : currencySymbol;
        return $"{symbol}{amount.ToString("N2", CultureInfo.InvariantCulture)}";
    }
}
