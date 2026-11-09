using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoRollingIngresoMathTests
{
    private static readonly DateOnly From = new(2025, 11, 9);
    private static readonly DateOnly To = new(2026, 11, 9);

    [Theory]
    [InlineData(PlatformSubscriptionInvoiceStatus.Authorized, "123", true)]
    [InlineData(PlatformSubscriptionInvoiceStatus.PendingManual, "123", false)]
    [InlineData(PlatformSubscriptionInvoiceStatus.Requesting, "123", false)]
    [InlineData(PlatformSubscriptionInvoiceStatus.Rejected, "123", false)]
    [InlineData(PlatformSubscriptionInvoiceStatus.Failed, "123", false)]
    [InlineData(PlatformSubscriptionInvoiceStatus.Unknown, "123", false)]
    [InlineData(PlatformSubscriptionInvoiceStatus.Authorized, null, false)]
    public void Include_StatusAndCae_Gates(PlatformSubscriptionInvoiceStatus status, string? cae, bool expected)
    {
        Assert.Equal(
            expected,
            MonotributoRollingIngresoMath.IncludeAuthorizedDocument(status, cae, To, From, To));
    }

    [Fact]
    public void Include_WindowEdges_Inclusive()
    {
        Assert.True(MonotributoRollingIngresoMath.IncludeAuthorizedDocument(
            PlatformSubscriptionInvoiceStatus.Authorized, "1", From, From, To));
        Assert.False(MonotributoRollingIngresoMath.IncludeAuthorizedDocument(
            PlatformSubscriptionInvoiceStatus.Authorized, "1", From.AddDays(-1), From, To));
    }

    [Fact]
    public void Net_SubtractsNc_AndFloorsAtZero()
    {
        Assert.Equal(7_000m, MonotributoRollingIngresoMath.NetIngresoBrutoArs(10_000m, 3_000m));
        Assert.Equal(0m, MonotributoRollingIngresoMath.NetIngresoBrutoArs(1_000m, 3_000m));
    }

    [Theory]
    [InlineData("2026-01-15", "2026-01-20", 1)]
    [InlineData("2026-01-15", "2026-06-15", 5)]
    [InlineData("2025-11-09", "2026-11-09", 12)]
    [InlineData("2025-10-09", "2026-11-09", 13)]
    public void CountMonthsOfHistory_Edges(string first, string eval, int expected)
    {
        Assert.Equal(
            expected,
            MonotributoRollingIngresoMath.CountMonthsOfHistory(DateOnly.Parse(first), DateOnly.Parse(eval)));
    }

    [Theory]
    [InlineData(1_000_000, 1, 12_000_000)]
    [InlineData(5_000_000, 5, 12_000_000)]
    [InlineData(12_000_000, 12, 12_000_000)]
    public void Annualize_ScalesByMonths(decimal rolling, int months, decimal expected)
    {
        Assert.Equal(expected, MonotributoRollingIngresoMath.Annualize(rolling, months));
    }
}
