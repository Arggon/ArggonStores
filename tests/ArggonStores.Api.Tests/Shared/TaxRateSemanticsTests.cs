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

    public static TheoryData<decimal> ValidFractions => [0m, 0.005m, 0.21m, 1m];
    public static TheoryData<decimal> OutOfRangeFractions => [-0.0001m, 1.0001m, 10m];
    public static TheoryData<decimal> ValidPercents => [0m, 0.01m, 21m, 100m];
    public static TheoryData<decimal> OutOfRangePercents => [-0.01m, 100.01m, 101m, 105m];
    public static TheoryData<decimal> SupportedPercentPrecisions => [0m, 0.5m, 10.25m];
    public static TheoryData<decimal> UnsupportedPercentPrecisions => [0.005m, 10.555m];
    public static TheoryData<decimal> SupportedFractionPrecisions => [0m, 0.0001m, 0.005m];
    public static TheoryData<decimal> RoundTripPercents => [21m, 0.5m, 100m];

    public static TheoryData<decimal, decimal> PercentToFractionCases => new()
    {
        { 21m, 0.21m },
        { 0.5m, 0.005m },
        { 100m, 1m },
        { 0m, 0m },
    };

    public static TheoryData<decimal, decimal> FractionToPercentCases => new()
    {
        { 0.21m, 21m },
        { 0.005m, 0.5m },
        { 1m, 100m },
        { 0m, 0m },
    };

    [Theory]
    [MemberData(nameof(ValidFractions))]
    public void IsValidFraction_BoundaryAndSupportedFractions_Accept(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [MemberData(nameof(OutOfRangeFractions))]
    public void IsValidFraction_OutOfRangeFractions_Reject(decimal fraction) =>
        Assert.False(TaxRateSemantics.IsValidFraction(fraction));

    [Theory]
    [MemberData(nameof(ValidPercents))]
    public void IsValidPercent_BoundaryAndSupportedPercents_Accept(decimal percent) =>
        Assert.True(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [MemberData(nameof(OutOfRangePercents))]
    public void IsValidPercent_OutOfRangePercents_Reject(decimal percent) =>
        Assert.False(TaxRateSemantics.IsValidPercent(percent));

    [Theory]
    [MemberData(nameof(SupportedPercentPrecisions))]
    public void IsAtSupportedPercentPrecision_AtOrAboveTheAdvertisedStep_Accepts(decimal percent) =>
        Assert.True(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [MemberData(nameof(UnsupportedPercentPrecisions))]
    public void IsAtSupportedPercentPrecision_FinerThanTheAdvertisedStep_Rejects(decimal percent) =>
        Assert.False(TaxRateSemantics.IsAtSupportedPercentPrecision(percent));

    [Theory]
    [MemberData(nameof(SupportedFractionPrecisions))]
    public void IsAtSupportedFractionPrecision_AtOrBelowTheStoredScale_Accepts(decimal fraction) =>
        Assert.True(TaxRateSemantics.IsAtSupportedFractionPrecision(fraction));

    [Fact]
    public void IsAtSupportedFractionPrecision_FinerThanTheStoredScale_Rejects() =>
        Assert.False(TaxRateSemantics.IsAtSupportedFractionPrecision(0.00005m));

    [Theory]
    [MemberData(nameof(PercentToFractionCases))]
    public void FractionFromPercent_ConvertsTheHumanPercentageToTheStoredFraction(decimal percent, decimal fraction) =>
        Assert.Equal(fraction, TaxRateSemantics.FractionFromPercent(percent));

    [Theory]
    [MemberData(nameof(FractionToPercentCases))]
    public void PercentFromFraction_ConvertsTheStoredFractionToTheHumanPercentage(decimal fraction, decimal percent) =>
        Assert.Equal(percent, TaxRateSemantics.PercentFromFraction(fraction));

    [Theory]
    [MemberData(nameof(RoundTripPercents))]
    public void PercentAndFractionConversions_RoundTripExactly(decimal percent)
    {
        var fraction = TaxRateSemantics.FractionFromPercent(percent);

        Assert.Equal(percent, TaxRateSemantics.PercentFromFraction(fraction));
    }
}
