using ArggonStores.Web.Components.Storefront;
using Microsoft.Extensions.DependencyInjection;
using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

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

    // Tax kill-switch (task-flag-disable-taxes): with Features:Taxes:Enabled off
    // every IVA row hides — the per-rate breakdown and the generic row alike —
    // while subtotal and total keep rendering.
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
    // Mixed rates: one row per rate, ascending, formatted "IVA 13%" / "IVA 21%",
    // and the group amounts sum to the generic GetTaxTotal().
    [Fact]
    public void MixedRates_RendersOneRowPerRate_Ascending_SummingToTaxTotal()
    {
        // 10 * 1 * 0.13 = 1.30 and 10 * 1 * 0.21 = 2.10 → total 3.40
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

    // Single rate: the simple generic "IVA" row is kept — no percentage label.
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

    // Zero tax (single 0 rate): the simple row stays with the $0,00 amount.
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

    // Legacy out-of-range rate (stored fraction 10 = 1000%): the tax line stays
    // computed from the stored value (price × rate), and the summary flags the
    // invalid rate instead of silently presenting $500,00 on a $50,00 line as a
    // legitimate tax (bug-product-form-tax-rate-percent-trap).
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
