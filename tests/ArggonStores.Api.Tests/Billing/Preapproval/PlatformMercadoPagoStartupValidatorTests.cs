using ArggonStores.Api.Options;
using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>#973 Slice 3a T-mp-3 — Production + flag on + missing secrets fails startup.</summary>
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
            }),
            NullLogger<PlatformMercadoPagoStartupValidator>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.StartAsync(CancellationToken.None));
        Assert.Contains("MERCADOPAGO_PLATFORM_ACCESS_TOKEN", ex.Message, StringComparison.Ordinal);
        Assert.Contains("MERCADOPAGO_WEBHOOK_SECRET", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("APP_USR-", ex.Message, StringComparison.Ordinal); // no secret values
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
}
