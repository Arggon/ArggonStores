using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Payment;
using Xunit;

namespace ArggonStores.Tests.Services;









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


        foreach (var method in Enum.GetValues<PaymentMethod>())
        {
            var label = PaymentMethodHelper.GetSpanishLabel(method.ToString());

            Assert.False(string.IsNullOrWhiteSpace(label));
            Assert.NotEqual(method.ToString(), label);
        }
    }
}
