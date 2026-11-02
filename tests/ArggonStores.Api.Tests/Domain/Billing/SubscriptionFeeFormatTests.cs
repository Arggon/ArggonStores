using ArggonStores.Shared.Formatting;

namespace ArggonStores.Api.Tests.Domain.Billing;

public class SubscriptionFeeFormatTests
{
    [Theory]
    [InlineData(19999, "$19.999")]
    [InlineData(44999, "$44.999")]
    [InlineData(99999, "$99.999")]
    [InlineData(199999, "$199.999")]
    [InlineData(349999, "$349.999")]
    [InlineData(1500000, "$1.500.000")]
    public void FormatWhole_UsesEsArThousands(decimal amount, string expected)
        => Assert.Equal(expected, SubscriptionFeeFormat.FormatWhole(amount));

    [Fact]
    public void FormatWhole_DesdePrefix()
        => Assert.Equal("desde $349.999", SubscriptionFeeFormat.FormatWhole(349999m, desdePrefix: true));
}
