using ArggonStores.Web.Tests.Common;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Rounding-rule tests for the dashboard rotation metric pair
/// (task-dashboard-hardcoded-metric-badge): value and change share one
/// documented rule — invariant culture, exactly one fraction digit — with the
/// change explicitly signed and zero unsigned, so the card can never again
/// read the mixed "0.0 / +0.04%" from QA triage.
/// </summary>
/// <remarks>
/// The locale assertions mutate the process culture, so the class joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class FormattingTurnoverTest
{
    [Theory]
    [InlineData(3.5, "3.5")]
    [InlineData(2.34, "2.3")]
    [InlineData(0, "0.0")]
    [InlineData(12.25, "12.3")] // decimal display rounding: half away from zero
    public void FormatTurnoverRate_RendersOneInvariantFractionDigit(decimal value, string expected)
    {
        Assert.Equal(expected, Formatting.FormatTurnoverRate(value));
    }

    [Theory]
    [InlineData(2.5, "+2.5")]
    [InlineData(0.04, "0.0")]  // rounds to zero at display precision: unsigned, no direction claimed
    [InlineData(-0.04, "0.0")] // same from the negative side — the shown number claims no direction
    [InlineData(-2.34, "-2.3")]
    [InlineData(0, "0.0")]     // zero is unsigned — a zero change claims no direction
    public void FormatTurnoverChange_RendersSignedOneInvariantFractionDigit(decimal change, string expected)
    {
        Assert.Equal(expected, Formatting.FormatTurnoverChange(change));
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void TurnoverFormats_UnderCommaDecimalCulture_StayInvariant(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            // The rotation card pairs value and change; both must keep the same
            // invariant precision under any browser locale.
            Assert.Equal("3.5", Formatting.FormatTurnoverRate(3.5m));
            Assert.Equal("+2.5", Formatting.FormatTurnoverChange(2.5m));
        });
    }
}
