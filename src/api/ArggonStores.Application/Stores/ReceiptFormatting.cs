using System.Globalization;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Formatting;

namespace ArggonStores.Application.Stores;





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
