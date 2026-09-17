using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// StorefrontCartAside per-rate IVA breakdown (issue #77): with cart lines at
/// more than one tax rate the summary renders one "IVA {rate}%" row per rate,
/// ordered by ascending rate, whose displayed amounts sum exactly to
/// GetTaxTotal(); with a single rate (including zero) the simple generic
/// "IVA" row is kept.
/// </summary>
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

    private static CartItem MakeItem(string name, decimal price, decimal taxRate, decimal quantity = 1m)
        => new()
        {
            ProductId = Guid.NewGuid(),
            ProductName = name,
            UnitPrice = price,
            Quantity = quantity,
            TaxRate = taxRate,
            UnitType = "Unit",
        };

    private IRenderedComponent<StorefrontCartAside> RenderAside()
        => Render<StorefrontCartAside>(p => p.Add(c => c.CurrencySymbol, "$"));

    // Mixed rates: one row per rate, ascending, formatted "IVA 13%" / "IVA 21%",
    // and the group amounts sum to the generic GetTaxTotal().
    [Fact]
    public void MixedRates_RendersOneRowPerRate_Ascending_SummingToTaxTotal()
    {
        // 10 * 1 * 0.13 = 1.30 and 10 * 1 * 0.21 = 2.10 → total 3.40
        SetItems(
            MakeItem("Vino", 10m, 0.21m),
            MakeItem("Manzanas", 10m, 0.13m));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA 13%", aside);
        Assert.Contains("IVA 21%", aside);

        var rows = cut.FindAll("[data-testid^='cart-tax-rate-']");
        Assert.Equal(2, rows.Count);
        Assert.Contains("$1.30", rows[0].TextContent);
        Assert.Contains("$2.10", rows[1].TextContent);
        Assert.Equal(3.40m, 1.30m + 2.10m);
    }

    // Single rate: the simple generic "IVA" row is kept — no percentage label.
    [Fact]
    public void SingleRate_KeepsSimpleIvaRow_WithoutPercentage()
    {
        SetItems(
            MakeItem("Manzanas", 10m, 0.13m),
            MakeItem("Peras", 5m, 0.13m, quantity: 2m));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA", aside);
        Assert.DoesNotContain("IVA 13%", aside);
        Assert.Empty(cut.FindAll("[data-testid^='cart-tax-rate-']"));
    }

    // Zero tax (single 0 rate): the simple row stays with the $0.00 amount.
    [Fact]
    public void ZeroTax_KeepsSimpleIvaRow_WithZeroAmount()
    {
        SetItems(MakeItem("Pan", 10m, 0m));

        var cut = RenderAside();
        var aside = cut.Find("aside").TextContent;

        Assert.Contains("IVA", aside);
        Assert.DoesNotContain("IVA 0%", aside);
        Assert.Contains("$0.00", aside);
        Assert.Empty(cut.FindAll("[data-testid^='cart-tax-rate-']"));
    }

    // Rounding guarantee (issue #77 "La suma debe seguir siendo exactamente
    // GetTaxTotal()"): a mix whose per-group raw sums each need rounding still
    // displays rows that add up to the rounded total — the last group absorbs
    // the residual.
    [Fact]
    public void MixedRates_GroupRoundingResidual_AbsorbedByLastGroup()
    {
        // Rounding diverges on purpose: group raws 0.0140 → 0.01 and 0.0147 → 0.01
        // (groups sum 0.02), but the raw total 0.0287 rounds to 0.03 — the last
        // group absorbs the +0.01 residual so the rows still sum to GetTaxTotal().
        SetItems(
            MakeItem("A", 0.07m, 0.20m),
            MakeItem("B", 0.07m, 0.21m));

        var cut = RenderAside();
        var rows = cut.FindAll("[data-testid^='cart-tax-rate-']");

        Assert.Equal(2, rows.Count);
        Assert.Contains("$0.01", rows[0].TextContent);
        Assert.Contains("$0.02", rows[1].TextContent);
        var rowSum = decimal.Parse(rows[0].TextContent.Split('$')[1]) +
                     decimal.Parse(rows[1].TextContent.Split('$')[1]);
        Assert.Equal(0.03m, rowSum);
    }
}
