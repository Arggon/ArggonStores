using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoTripwireEvaluatorTests
{
    private const decimal CapA = MonotributoTripwireEvaluator.DefaultRecategorizationCapArs;
    private const decimal CapK = MonotributoTripwireEvaluator.DefaultRegimeExitCapArs;

    [Theory]
    [InlineData(0, MonotributoTripwireLevel.None)]
    [InlineData(8_406_587.31, MonotributoTripwireLevel.None)]
    [InlineData(8_406_587.32, MonotributoTripwireLevel.Watch)] // 70% of A
    [InlineData(10_207_998.87, MonotributoTripwireLevel.Watch)]
    [InlineData(10_207_998.88, MonotributoTripwireLevel.Urgent)] // 85% of A
    [InlineData(12_009_410.45, MonotributoTripwireLevel.Urgent)] // at cap — not breach
    [InlineData(12_009_410.46, MonotributoTripwireLevel.Breach)]
    public void Classify_RecategorizationA_Boundaries(decimal value, MonotributoTripwireLevel expected)
    {
        Assert.Equal(expected, MonotributoTripwireEvaluator.Classify(value, CapA));
    }

    [Theory]
    [InlineData(88_627_587.12, MonotributoTripwireLevel.None)]
    [InlineData(88_627_587.13, MonotributoTripwireLevel.Watch)] // 70% of K
    [InlineData(107_619_212.94, MonotributoTripwireLevel.Urgent)] // 85% of K
    [InlineData(126_610_838.75, MonotributoTripwireLevel.Urgent)]
    [InlineData(126_610_838.76, MonotributoTripwireLevel.Breach)]
    public void Classify_RegimeExitK_Boundaries(decimal value, MonotributoTripwireLevel expected)
    {
        Assert.Equal(expected, MonotributoTripwireEvaluator.Classify(value, CapK));
    }

    [Fact]
    public void Tracks_AreIndependent_SameValueDifferentCaps()
    {
        // Between A watch and K watch: A trips, K does not.
        var value = 9_000_000m;
        Assert.Equal(MonotributoTripwireLevel.Watch, MonotributoTripwireEvaluator.Classify(value, CapA));
        Assert.Equal(MonotributoTripwireLevel.None, MonotributoTripwireEvaluator.Classify(value, CapK));
    }

    [Fact]
    public void Projection_SoftensToWatch_NeverUrgentOrBreach()
    {
        var cap = new MonotributoCapThresholds(
            CapA, "A 2026-08", MonotributoTripwireAudit.Tracks.ProjectionRecategorization, 0.70m, 0.85m);
        var aboveCap = MonotributoTripwireEvaluator.EvaluateMetric(
            20_000_000m, new DateOnly(2026, 11, 9), new DateOnly(2026, 11, 9), cap, isProjection: true);
        Assert.Equal(MonotributoTripwireLevel.Watch, aboveCap.Level);
        Assert.True(aboveCap.IsProjection);
        Assert.Equal(MonotributoTripwireAudit.Tracks.ProjectionRecategorization, aboveCap.Track);
    }

    [Fact]
    public void FormatArs_UsesEsArGrouping()
    {
        Assert.Equal("$8.406.587,32", MonotributoArsFormat.Format(8_406_587.32m));
        Assert.Equal("$12.009.410,45", MonotributoArsFormat.Format(CapA));
        Assert.Equal("$126.610.838,75", MonotributoArsFormat.Format(CapK));
    }

    [Fact]
    public void UnitPriceRule_ServicesAlwaysNotApplicable()
    {
        var result = MonotributoUnitPriceRule.Evaluate(
            MonotributoActivityKind.Services,
            349_999m,
            MonotributoUnitPriceRule.DefaultGoodsMaxUnitPriceArs,
            checkEnabled: true);
        Assert.Equal(MonotributoUnitPriceCheckOutcome.NotApplicableForServices, result.Outcome);
    }
}
