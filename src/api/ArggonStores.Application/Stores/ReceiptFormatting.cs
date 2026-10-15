using System.Globalization;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Formatting;

namespace ArggonStores.Application.Stores;

/// <summary>
/// Receipt money formatting. Delegates to the app-wide <see cref="MoneyFormat"/>
/// (Argentine style "$1.234,56"), with explicit separators so the host culture never changes it.
/// </summary>
public static class ReceiptFormatting
{
    public static string FormatMoney(decimal amount, string currencySymbol)
    {
        var symbol = string.IsNullOrWhiteSpace(currencySymbol)
            ? PosSettings.DefaultCurrencySymbol
            : currencySymbol;
        return MoneyFormat.Format(amount, symbol);
    }
}
