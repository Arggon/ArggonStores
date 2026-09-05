using System.Globalization;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Configuration;
using Xunit;

namespace ArggonStores.Tests.Services;

[Collection(nameof(CultureSensitiveCollection))]
public class ReceiptFormattingTests
{
    [Fact]
    public void FormatMoney_UnderEsArCulture_RendersInvariantFormat()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-AR");

            var result = ReceiptFormatting.FormatMoney(1234.5m, PosSettings.DefaultCurrencySymbol);

            Assert.Equal("$1,234.50", result);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void FormatMoney_Zero_RendersInvariantZero()
    {
        var result = ReceiptFormatting.FormatMoney(0m, "$");

        Assert.Equal("$0.00", result);
    }

    [Fact]
    public void FormatMoney_WithCustomSymbol_PrefixesAmount()
    {
        var result = ReceiptFormatting.FormatMoney(1234.5m, "S/");

        Assert.Equal("S/1,234.50", result);
    }

    [Fact]
    public void FormatMoney_WithNullOrWhitespaceSymbol_FallsBackToDefault()
    {
        Assert.Equal("$0.00", ReceiptFormatting.FormatMoney(0m, null!));
        Assert.Equal("$0.00", ReceiptFormatting.FormatMoney(0m, "   "));
    }
}
