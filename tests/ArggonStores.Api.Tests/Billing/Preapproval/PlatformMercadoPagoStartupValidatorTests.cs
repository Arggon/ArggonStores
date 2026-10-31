using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>#973 Slice 3a T-mp-3 / Security P2-2 — Production + flag on rejects missing/sandbox secrets.</summary>
public class PlatformMercadoPagoStartupValidatorTests
{
    [Fact]
    public async Task T_mp_3_Production_FlagOn_MissingSecret_Throws()
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var sut = new PlatformMercadoPagoStartupValidator(
            env.Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "",
                WebhookSecret = "",
                UseSandbox = false,
            }),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.StartAsync(CancellationToken.None));
        Assert.Contains("AccessToken", ex.Message, StringComparison.Ordinal);
        Assert.Contains("WebhookSecret", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("APP_USR-", ex.Message, StringComparison.Ordinal); // no secret values
    }

    [Fact]
    public async Task Production_FlagOn_TestToken_Throws()
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var sut = new PlatformMercadoPagoStartupValidator(
            env.Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "TEST-abc-should-never-appear-in-exception",
                WebhookSecret = "whsec",
                UseSandbox = false,
            }),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.StartAsync(CancellationToken.None));
        Assert.Contains("AccessToken(sandbox/TEST)", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("TEST-abc", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("should-never-appear", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_FlagOn_UseSandbox_Throws()
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var sut = new PlatformMercadoPagoStartupValidator(
            env.Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "APP_USR-prod-looking-token",
                WebhookSecret = "whsec",
                UseSandbox = true,
            }),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.StartAsync(CancellationToken.None));
        Assert.Contains("UseSandbox", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("APP_USR-prod-looking-token", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_FlagOff_MissingSecret_DoesNotThrow()
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Production);

        var sut = new PlatformMercadoPagoStartupValidator(
            env.Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = false }),
            Options.Create(new PlatformMercadoPagoOptions()),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        await sut.StartAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Development_FlagOn_MissingSecret_DoesNotThrow()
    {
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(Environments.Development);

        var sut = new PlatformMercadoPagoStartupValidator(
            env.Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            Options.Create(new PlatformMercadoPagoOptions()),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        await sut.StartAsync(CancellationToken.None);
    }

    [Fact]
    public void LooksLikeSandboxOrTestToken_DetectsPrefixes()
    {
        Assert.True(PlatformMercadoPagoStartupValidator.LooksLikeSandboxOrTestToken("TEST-xyz"));
        Assert.True(PlatformMercadoPagoStartupValidator.LooksLikeSandboxOrTestToken("sandbox-xyz"));
        Assert.False(PlatformMercadoPagoStartupValidator.LooksLikeSandboxOrTestToken("APP_USR-live"));
        Assert.False(PlatformMercadoPagoStartupValidator.LooksLikeSandboxOrTestToken(""));
    }
}
