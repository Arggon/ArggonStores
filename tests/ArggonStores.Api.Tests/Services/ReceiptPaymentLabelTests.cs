using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Payment;
using Xunit;

namespace ArggonStores.Tests.Services;

/// <summary>
/// The receipt surfaces must render the same Spanish payment vocabulary as the
/// POS UI (bug-receipt-cash-label-spanish): the raw enum name ("Cash", "Card")
/// must never leak onto a receipt. ReceiptService builds the PDF label as
/// GetSpanishLabel(sale.PaymentMethod.ToString()) — pin that mapping per enum
/// value here, mirroring the UI theory in
/// tests/ArggonStores.Web.Tests/Components/ReceiptComponentTest.cs.
/// </summary>
public class ReceiptPaymentLabelTests
{
    [Theory]
    [InlineData(PaymentMethod.Cash, "Efectivo")]
    [InlineData(PaymentMethod.Card, "Tarjeta")]
    public void Label_PerPaymentMethod_MatchesUiSpanishVocabulary(PaymentMethod method, string expected)
    {
        var label = PaymentMethodHelper.GetSpanishLabel(method.ToString());

        Assert.Equal(expected, label);
    }

    [Fact]
    public void Label_ForEveryEnumValue_IsMapped_NotTheRawName()
    {
        // Guards future PaymentMethod additions: an unmapped enum value falls
        // through the helper's passthrough branch and would fail here.
        foreach (var method in Enum.GetValues<PaymentMethod>())
        {
            var label = PaymentMethodHelper.GetSpanishLabel(method.ToString());

            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.NotEqual(method.ToString(), label);
        }
    }
}
