using ArggonStores.Api.Options;
using ArggonStores.Api.Services;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoIssuerCuitWarningServiceTests
{
    [Fact]
    public async Task StartAsync_FlagOnAndEmptyCuit_LogsConstantWarningWithoutCuitValue()
    {
        var log = new CapturingLogger<MonotributoIssuerCuitWarningService>();
        var options = ValidOn();
        options.MonotributoIssuerCuit = "";
        var sut = new MonotributoIssuerCuitWarningService(Options.Create(options), log);

        await sut.StartAsync(CancellationToken.None);

        Assert.Contains(log.Entries, e =>
            e.Level == LogLevel.Warning
            && e.Message == BillingOptionsValidator.IssuerCuitNotConfiguredWarning);
        Assert.All(log.Entries, e => AssertDoesNotContainCuit(e.Message));
    }

    [Fact]
    public async Task StartAsync_FlagOff_DoesNotLog()
    {
        var log = new CapturingLogger<MonotributoIssuerCuitWarningService>();
        var sut = new MonotributoIssuerCuitWarningService(
            Options.Create(new BillingOptions { MonotributoTripwireEnabled = false, MonotributoIssuerCuit = "" }),
            log);

        await sut.StartAsync(CancellationToken.None);

        Assert.DoesNotContain(log.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task StartAsync_FlagOnAndValidCuit_DoesNotLog()
    {
        var log = new CapturingLogger<MonotributoIssuerCuitWarningService>();
        var sut = new MonotributoIssuerCuitWarningService(Options.Create(ValidOn()), log);

        await sut.StartAsync(CancellationToken.None);

        Assert.DoesNotContain(log.Entries, e => e.Level == LogLevel.Warning);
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

    private static void AssertDoesNotContainCuit(string message)
    {
        Assert.DoesNotContain("20111111112", message, StringComparison.Ordinal);
        Assert.DoesNotContain("20-11111111-2", message, StringComparison.Ordinal);
    }
}
