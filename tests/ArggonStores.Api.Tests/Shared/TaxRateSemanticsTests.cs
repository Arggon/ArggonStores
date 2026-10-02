using ArggonStores.Shared.Products;

namespace ArggonStores.Tests.Shared;

/// <summary>
/// Direct pins for the tax-rate scale contract (spec product-tax-rate-input-141,
/// PR #576): the conversion helpers and the fraction/percentage bounds live once
/// in <see cref="TaxRateSemantics"/> and are reused by the API validation and the
/// POS product form, so the bounds and the supported scales are pinned here
/// against drift. The behavior built on top of them is pinned end to end by
/// ProductsCrudTests (API), ProductFormModalTest / ProductFormModalCultureTest
/// (form) and SaleTaxRateHardFailTests (sale boundary).
/// </summary>
public class TaxRateSemanticsTests
{
    // The stored-scale constant IS the decimal(18,4) column contract
    // (PosDbContext Product/SaleItem/EcommerceOrderItem/CartItem mappings) and
    // MaxPercentDecimalDigits is the POS input's advertised 0.01% step; if either
    // moves, the column scale or the input step must move with it deliberately.
    [Fact]
    public void Scale_Constants_MatchThePersistenceAndInputContract()
    {
        Assert.Equal(2, TaxRateSemantics.MaxPercentDecimalDigits);
        Assert.Equal(4, TaxRateSemantics.MaxFractionDecimalDigits);
        Assert.Equal(TaxRateSemantics.MaxPercentDecimalDigits + 2, TaxRateSemantics.MaxFractionDecimalDigits);
    }

    [Theory]
    [InlineData(0)]      // floor stays valid
    [InlineData(0.005)]  // the finest supported sub-percent fraction (0.5%)
    [InlineData(0.21)]   // the canonical fraction
    [InlineData(1)]      // ceiling stays valid
    public void IsValidFraction_BoundaryAndSupportedFractions_Accept(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [InlineData(-0.0001)] // just below the floor
    [InlineData(1.0001)]  // just above the ceiling
    [InlineData(10)]      // the classic percent-typed legacy row (1000%)
    public void IsValidFraction_OutOfRangeFractions_Reject(decimal fraction) =>
        Assert.False(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [InlineData(0)]     // floor stays valid
    [InlineData(0.01)]  // the input's advertised step
    [InlineData(21)]    // the canonical percentage
    [InlineData(100)]   // ceiling stays valid
    public void IsValidPercent_BoundaryAndSupportedPercents_Accept(decimal percent) =>
        Assert.True(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [InlineData(-0.01)]  // just below the floor
    [InlineData(100.01)] // just above the ceiling
    [InlineData(101)]    // typed out-of-range entry
    [InlineData(105)]    // the comma-sanitized "10,5" → 105 browser text
    public void IsValidPercent_OutOfRangePercents_Reject(decimal percent) =>
        Assert.False(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]   // one percent fraction digit
    [InlineData(10.25)] // the full two advertised digits
    public void IsAtSupportedPercentPrecision_AtOrAboveTheAdvertisedStep_Accepts(decimal percent) =>
        Assert.True(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [InlineData(0.005)]  // three percent fraction digits — finer than the input's step
    [InlineData(10.555)]
    public void IsAtSupportedPercentPrecision_FinerThanTheAdvertisedStep_Rejects(decimal percent) =>
        Assert.False(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [InlineData(0)]
    [InlineData(0.0001)] // the finest fraction the scale-4 column stores exactly
    [InlineData(0.005)]  // 0.5%
    public void IsAtSupportedFractionPrecision_AtOrBelowTheStoredScale_Accepts(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsAtSupportedFractionPrecision(fraction));

    [Fact]
    public void IsAtSupportedFractionPrecision_FinerThanTheStoredScale_Rejects() =>
        // 0.00005 cannot survive decimal(18,4) without rounding — the API's
        // client-agnostic backstop rejects it (ProductsCrudTests pins the 400).
        Assert.False(TaxRateSemantics.IsAtSupportedFractionPrecision(0.00005m));

    [Theory]
    [InlineData(21, 0.21)]
    [InlineData(0.5, 0.005)]
    [InlineData(100, 1)]
    [InlineData(0, 0)]
    public void FractionFromPercent_ConvertsTheHumanPercentageToTheStoredFraction(decimal percent, decimal fraction) =>
        Assert.Equal(fraction, TaxRateSemantics.FractionFromPercent(percent));

    [Theory]
    [InlineData(0.21, 21)]
    [InlineData(0.005, 0.5)]
    [InlineData(1, 100)]
    [InlineData(0, 0)]
    public void PercentFromFraction_ConvertsTheStoredFractionToTheHumanPercentage(decimal fraction, decimal percent) =>
        Assert.Equal(percent, TaxRateSemantics.PercentFromFraction(fraction));

    [Theory]
    [InlineData(21)]
    [InlineData(0.5)]
    [InlineData(100)]
    public void PercentAndFractionConversions_RoundTripExactly(decimal percent)
    {
        var fraction = TaxRateSemantics.FractionFromPercent(percent);

        Assert.Equal(percent, TaxRateSemantics.PercentFromFraction(fraction));
    }
}
