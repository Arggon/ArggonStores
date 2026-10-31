using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Domain.Billing;

public class SubscriptionPlanDomainTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<SubscriptionPlan> SeedPlans() =>
    [
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m, true, Now),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B1, "B1", "Comercio", 44999.00m, 1_500_001m, 5_000_001m, true, Now),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B2, "B2", "Pro", 99999.00m, 5_000_001m, 15_000_001m, true, Now),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B3, "B3", "Empresa", 199999.00m, 15_000_001m, 40_000_001m, true, Now),
        SubscriptionPlan.Create(SubscriptionPlan.SeedIds.B4, "B4", "Empresa+", 349999.00m, 40_000_001m, null, false, Now),
    ];

    [Fact]
    public void T_plan_1_SeedAmountsEdgesIsSelfServeExact()
    {
        var plans = SeedPlans();
        Assert.Equal(19999.00m, plans[0].AmountArs);
        Assert.Equal(0m, plans[0].VolumeMinArs);
        Assert.Equal(1_500_001m, plans[0].VolumeMaxArs);
        Assert.True(plans[0].IsSelfServe);
        Assert.Equal(44999.00m, plans[1].AmountArs);
        Assert.False(plans[4].IsSelfServe);
        Assert.Null(plans[4].VolumeMaxArs);
        Assert.Equal(349999.00m, plans[4].AmountArs);
    }

    [Theory]
    [InlineData(0, "B0")]
    [InlineData(1_500_000, "B0")]
    [InlineData(1_500_001, "B1")]
    [InlineData(5_000_000, "B1")]
    [InlineData(5_000_001, "B2")]
    [InlineData(40_000_000, "B3")]
    [InlineData(40_000_001, "B4")]
    [InlineData(999_999_999, "B4")]
    public void T_plan_2_MinMaxHalfOpenBoundaries(decimal volume, string expectedCode)
    {
        var match = SeedPlans().Single(p => p.MatchesVolume(volume));
        Assert.Equal(expectedCode, match.Code);
    }

    [Fact]
    public void T_plan_3_PublishedPlansNonOverlapContiguous()
    {
        SubscriptionPlan.AssertPublishedContiguousNonOverlapping(SeedPlans());
    }
}
