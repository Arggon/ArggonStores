using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class BillingOptionsValidatorMonotributoTests
{
    private readonly BillingOptionsValidator _v = new();

    [Fact]
    public void FlagOff_SkipsMonotributoChecks()
    {
        var o = new BillingOptions { MonotributoTripwireEnabled = false, MonotributoCapArs = 0m };
        Assert.False(_v.Validate(null, o).Failed);
    }

    [Fact]
    public void FlagOn_RequiresPositiveCapAndLabel()
    {
        var o = ValidOn();
        o.MonotributoCapArs = 0m;
        Assert.True(_v.Validate(null, o).Failed);

        o = ValidOn();
        o.MonotributoCapLabel = " ";
        Assert.True(_v.Validate(null, o).Failed);
    }

    [Fact]
    public void FlagOn_RejectsBadRatiosAndNegativeExitCap()
    {
        var o = ValidOn();
        o.MonotributoWatchRatio = 1m;
        Assert.True(_v.Validate(null, o).Failed);

        o = ValidOn();
        o.MonotributoUrgentRatio = 0.5m; // ≤ watch
        Assert.True(_v.Validate(null, o).Failed);

        o = ValidOn();
        o.MonotributoExitCapArs = -1m;
        Assert.True(_v.Validate(null, o).Failed);
    }

    [Fact]
    public void FlagOn_ValidDefaults_Succeed()
    {
        Assert.False(_v.Validate(null, ValidOn()).Failed);
        Assert.Null(BillingOptionsValidator.GetMonotributoIssuerCuitWarning(ValidOn()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("201111111")]
    [InlineData("2011111111A")]
    public void FlagOn_EmptyOrInvalidCuit_DoesNotFailStartup_ButWarns(string cuit)
    {
        var o = ValidOn();
        o.MonotributoIssuerCuit = cuit;
        var result = _v.Validate(null, o);
        Assert.False(result.Failed);
        var warning = BillingOptionsValidator.GetMonotributoIssuerCuitWarning(o);
        Assert.NotNull(warning);
        Assert.Contains("11-digit CUIT", warning, StringComparison.Ordinal);
        Assert.Contains("startup does not fail", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void FlagOn_DashedElevenDigitCuit_HasNoWarning()
    {
        var o = ValidOn();
        o.MonotributoIssuerCuit = "20-11111111-2";
        Assert.False(_v.Validate(null, o).Failed);
        Assert.Null(BillingOptionsValidator.GetMonotributoIssuerCuitWarning(o));
    }

    [Fact]
    public void FlagOff_EmptyCuit_HasNoWarning()
    {
        var o = new BillingOptions { MonotributoTripwireEnabled = false, MonotributoIssuerCuit = "" };
        Assert.False(_v.Validate(null, o).Failed);
        Assert.Null(BillingOptionsValidator.GetMonotributoIssuerCuitWarning(o));
    }

    private static BillingOptions ValidOn() => new()
    {
        MonotributoTripwireEnabled = true,
        MonotributoCapArs = MonotributoDefaults.RecategorizationCapArs,
        MonotributoCapLabel = MonotributoDefaults.RecategorizationCapLabel,
        MonotributoExitCapArs = MonotributoDefaults.RegimeExitCapArs,
        MonotributoExitCapLabel = MonotributoDefaults.RegimeExitCapLabel,
        MonotributoWatchRatio = MonotributoDefaults.WatchRatio,
        MonotributoUrgentRatio = MonotributoDefaults.UrgentRatio,
        MonotributoUnitPriceMaxArs = 716_840.77m,
        MonotributoIssuerCuit = "20111111112",
    };
}
