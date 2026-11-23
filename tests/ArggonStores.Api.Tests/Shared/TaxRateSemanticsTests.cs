using ArggonStores.Shared.Products;

namespace ArggonStores.Tests.Shared;










public class TaxRateSemanticsTests
{




    [Fact]
    public void Scale_Constants_MatchThePersistenceAndInputContract()
    {
        Assert.Equal(2, TaxRateSemantics.MaxPercentDecimalDigits);
        Assert.Equal(4, TaxRateSemantics.MaxFractionDecimalDigits);
        Assert.Equal(TaxRateSemantics.MaxPercentDecimalDigits + 2, TaxRateSemantics.MaxFractionDecimalDigits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.005)]
    [InlineData(0.21)]
    [InlineData(1)]
    public void IsValidFraction_BoundaryAndSupportedFractions_Accept(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [InlineData(-0.0001)]
    [InlineData(1.0001)]
    [InlineData(10)]
    public void IsValidFraction_OutOfRangeFractions_Reject(decimal fraction) =>
        Assert.False(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [InlineData(0)]
    [InlineData(0.01)]
    [InlineData(21)]
    [InlineData(100)]
    public void IsValidPercent_BoundaryAndSupportedPercents_Accept(decimal percent) =>
        Assert.True(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    [InlineData(101)]
    [InlineData(105)]
    public void IsValidPercent_OutOfRangePercents_Reject(decimal percent) =>
        Assert.False(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(10.25)]
    public void IsAtSupportedPercentPrecision_AtOrAboveTheAdvertisedStep_Accepts(decimal percent) =>
        Assert.True(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [InlineData(0.005)]
    [InlineData(10.555)]
    public void IsAtSupportedPercentPrecision_FinerThanTheAdvertisedStep_Rejects(decimal percent) =>
        Assert.False(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [InlineData(0)]
    [InlineData(0.0001)]
    [InlineData(0.005)]
    public void IsAtSupportedFractionPrecision_AtOrBelowTheStoredScale_Accepts(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsAtSupportedFractionPrecision(fraction));

    [Fact]
    public void IsAtSupportedFractionPrecision_FinerThanTheStoredScale_Rejects() =>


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
