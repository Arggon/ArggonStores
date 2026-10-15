using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Services;

[Collection(nameof(CultureSensitiveCollection))]
public class FormattingLocaleTest : BunitContext
{
    [Fact]
    public void FormatMoney_UnderEsArCulture_RendersArgentineFormat()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-AR");

            Assert.Equal("$1.234,50", Formatting.FormatMoney(1234.5m));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void CartWeightItem_UnderEsArCulture_RendersArgentineMoneyInMarkup()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-AR");

            var items = new List<CartItem>
            {
                new CartItem
                {
                    ProductId = Guid.NewGuid(),
                    ProductName = "Test Product",
                    UnitType = "Weight",
                    UnitPrice = 1234.5m,
                    Quantity = 1,
                    Weight = 0.5m,
                    LineTotal = 617.25m,
                },
            }.AsReadOnly();
            var cartState = new Mock<ICartState>();
            cartState.SetupGet(x => x.Items).Returns(items);
            cartState.SetupGet(x => x.SelectedIndex).Returns(-1);

            Services.AddSingleton(cartState.Object);

            var cut = Render<Cart>();

            Assert.Contains("0.5 kg × $1.234,50/kg", cut.Markup);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
