using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;








public class StorefrontCartAsideTaxBreakdownTest : BunitContext
{
    private readonly Mock<IStorefrontCartState> _cartState = new();
    private readonly Mock<ICustomerSessionState> _customerSession = new();

    public StorefrontCartAsideTaxBreakdownTest()
    {
        _cartState.Setup(c => c.Items).Returns(new List<CartItem>().AsReadOnly());
        _cartState.Setup(c => c.LineErrors).Returns(new Dictionary<Guid, CartLineError>());
        _cartState.Setup(c => c.GetSubTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTaxTotal()).Returns(0m);
        _cartState.Setup(c => c.GetTotal()).Returns(0m);
        _cartState.Setup(c => c.AreTaxesEnabled).Returns(true); _cartState.Setup(c => c.GetTotal()).Returns(0m);

        Services.AddSingleton(_cartState.Object);
        Services.AddSingleton(_customerSession.Object);
    }

    private void SetItems(params CartItem[] items)
    {
        _cartState.Setup(c => c.Items).Returns(items.ToList().AsReadOnly());
        _cartState.Setup(c => c.GetSubTotal()).Returns(items.Sum(i => i.UnitPrice * i.Quantity));
        _cartState.Setup(c => c.GetTaxTotal())
            .Returns(Math.Round(items.Sum(i => i.UnitPrice * i.Quantity * i.TaxRate), 2, MidpointRounding.AwayFromZero));
        _cartState.Setup(c => c.GetTotal())
            .Returns(Math.Round(items.Sum(i => i.UnitPrice * i.Quantity * (1 + i.TaxRate)), 2, MidpointRounding.AwayFromZero));
    }

    private IRenderedComponent<StorefrontCartAside> RenderAside()
        => Render<StorefrontCartAside>(p => p.Add(c => c.CurrencySymbol, "$"));




    [Fact]
    public void TaxesDisabled_HidesEveryIvaRow()
    {
        SetItems(MakeItem(name: "Vino", price: 10m, taxRate: 0.21m, quantity: 1m, unitType: "Unit"));
        _cartState.Setup(c => c.AreTaxesEnabled).Returns(false);

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.DoesNotContain("IVA", aside);
        Assert.Empty(cut.FindAll("[data-testid='cart-tax-rate-']"));
        Assert.Empty(cut.FindAll("[data-testid^='cart-tax-rate-']"));
    }


    [Fact]
    public void MixedRates_RendersOneRowPerRate_Ascending_SummingToTaxTotal()
    {

        SetItems(
            MakeItem(name: "Vino", price: 10m, taxRate: 0.21m, quantity: 1m, unitType: "Unit"),
            MakeItem(name: "Manzanas", price: 10m, taxRate: 0.13m, quantity: 1m, unitType: "Unit"));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA 13%", aside);
        Assert.Contains("IVA 21%", aside);

        var rows = cut.FindAll("[data-testid^='cart-tax-rate-']");
        Assert.Equal(2, rows.Count);
        Assert.Contains("$1,30", rows[0].TextContent);
        Assert.Contains("$2,10", rows[1].TextContent);
        Assert.Equal(3.40m, 1.30m + 2.10m);
    }


    [Fact]
    public void SingleRate_KeepsSimpleIvaRow_WithoutPercentage()
    {
        SetItems(
            MakeItem(name: "Manzanas", price: 10m, taxRate: 0.13m, quantity: 1m, unitType: "Unit"),
            MakeItem(name: "Peras", price: 5m, taxRate: 0.13m, quantity: 2m, unitType: "Unit"));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA", aside);
        Assert.DoesNotContain("IVA 13%", aside);
        Assert.Empty(cut.FindAll("[data-testid^='cart-tax-rate-']"));
    }


    [Fact]
    public void ZeroTax_KeepsSimpleIvaRow_WithZeroAmount()
    {
        SetItems(MakeItem(name: "Pan", price: 10m, taxRate: 0m, quantity: 1m, unitType: "Unit"));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA", aside);
        Assert.DoesNotContain("IVA 0%", aside);
        Assert.Contains("$0,00", aside);
        Assert.Empty(cut.FindAll("[data-testid^='cart-tax-rate-']"));
    }





    [Fact]
    public void MixedRates_GroupRoundingResidual_AbsorbedByLastGroup()
    {



        SetItems(
            MakeItem(name: "A", price: 0.07m, taxRate: 0.20m, quantity: 1m, unitType: "Unit"),
            MakeItem(name: "B", price: 0.07m, taxRate: 0.21m, quantity: 1m, unitType: "Unit"));

        var cut = RenderAside();
        var rows = cut.FindAll("[data-testid^='cart-tax-rate-']");

        Assert.Equal(2, rows.Count);
        Assert.Contains("$0,01", rows[0].TextContent);
        Assert.Contains("$0,02", rows[1].TextContent);
        var rowSum = decimal.Parse(rows[0].TextContent.Split('$')[1], ArggonStores.Shared.Formatting.MoneyFormat.NumberFormat) +
                     decimal.Parse(rows[1].TextContent.Split('$')[1], ArggonStores.Shared.Formatting.MoneyFormat.NumberFormat);
        Assert.Equal(0.03m, rowSum);
    }





    [Fact]
    public void OutOfRangeRate_FlagsTheTaxLine_WithTheStoredFractionAmount()
    {
        SetItems(MakeItem(name: "Producto", price: 50m, taxRate: 10m, quantity: 1m, unitType: "Unit"));

        var cut = RenderAside();

        Assert.NotNull(cut.Find("[data-testid='cart-invalid-tax-rate-warning']"));
        Assert.Contains("$500,00", cut.Find("aside").TextContent);
    }

    [Fact]
    public void ValidRates_DoNotShowTheInvalidTaxRateWarning()
    {
        SetItems(MakeItem(name: "Manzanas", price: 50m, taxRate: 0.21m, quantity: 1m, unitType: "Unit"));

        var cut = RenderAside();

        Assert.Empty(cut.FindAll("[data-testid='cart-invalid-tax-rate-warning']"));
        Assert.Contains("$10,50", cut.Find("aside").TextContent);
    }
}
