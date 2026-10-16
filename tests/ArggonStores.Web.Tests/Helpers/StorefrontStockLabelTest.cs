using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

public class StorefrontStockLabelTest
{
    [Theory]
    [InlineData(0, "Unit", "Agotado")]
    [InlineData(-2, "Unit", "Agotado")]
    [InlineData(0.5, "Unit", "Agotado")]
    [InlineData(1, "Unit", "Queda 1 unidad")]
    [InlineData(3, "Unit", "Quedan 3 unidades")]
    [InlineData(2.5, "Weight", "Quedan 2,5 kg")]
    [InlineData(12, "Weight", "Quedan 12 kg")]
    [InlineData(1.25, "Volume", "Quedan 1,25 lt")]
    [InlineData(0, "Weight", "Agotado")]
    public void For_RendersHonestEsArCopy(decimal available, string unitType, string expected)
    {
        Assert.Equal(expected, StorefrontStockLabel.For(available, unitType));
    }
}
