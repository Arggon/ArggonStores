using ArggonStores.Shared.Federation;
using ArggonStores.Web.Components.Settings;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public sealed class CloudFederationSettingsSectionTest : BunitContext
{
    [Fact]
    public void CloudMode_DoesNotRenderFederationCard()
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(f => f.IsSelfHosted).Returns(false);
        Services.AddSingleton(flags.Object);
        Services.AddSingleton(Mock.Of<IFederationClient>());

        var cut = Render<CloudFederationSettingsSection>();

        Assert.Empty(cut.FindAll("[data-testid='cloud-federation-section']"));
    }

    [Fact]
    public void SelfHostedMode_RendersStatusAndTriggersSync()
    {
        var instanceId = Guid.NewGuid();
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(f => f.IsSelfHosted).Returns(true);

        var client = new Mock<IFederationClient>();
        client.Setup(c => c.GetStatusAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FederationStatusDto
            {
                IsSelfHosted = true,
                Enabled = true,
                CloudEndpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://mi-almacen.ejemplo.com/storefront/mi-almacen",
                IsRegistered = false
            });
        client.Setup(c => c.TriggerSyncAsync("https://mi-almacen.ejemplo.com/storefront/mi-almacen", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FederationStatusDto
            {
                IsSelfHosted = true,
                Enabled = true,
                CloudEndpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://mi-almacen.ejemplo.com/storefront/mi-almacen",
                InstanceId = instanceId,
                IsRegistered = true,
                LastSyncedAtUtc = DateTime.UtcNow
            });

        Services.AddSingleton(flags.Object);
        Services.AddSingleton(client.Object);

        var cut = Render<CloudFederationSettingsSection>();
        cut.WaitForAssertion(() => Assert.Contains("Registro en la nube oficial", cut.Markup));
        Assert.Contains("Pendiente", cut.Markup);

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Registrada", cut.Markup));
        Assert.Contains(instanceId.ToString(), cut.Markup);
    }

    [Fact]
    public void SelfHostedMode_ShowsTheSellerDataWarning_NonBlocking_WhenDataIsIncomplete()
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(f => f.IsSelfHosted).Returns(true);

        var client = new Mock<IFederationClient>();
        client.Setup(c => c.GetStatusAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FederationStatusDto
            {
                IsSelfHosted = true,
                Enabled = true,
                CloudEndpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://mi-almacen.ejemplo.com/storefront/mi-almacen",
                InstanceId = Guid.NewGuid(),
                IsRegistered = true,
                LastSyncedAtUtc = DateTime.UtcNow,
                MissingSellerData = ["CUIT", "Correo de contacto"]
            });

        Services.AddSingleton(flags.Object);
        Services.AddSingleton(client.Object);

        var cut = Render<CloudFederationSettingsSection>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='federation-seller-data-warning']")));
        var warning = cut.Find("[data-testid='federation-seller-data-warning']");
        Assert.Contains("Res. SC 270/2020", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("CUIT", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Correo de contacto", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Detalles de la tienda", warning.TextContent, StringComparison.Ordinal);
        Assert.Contains("Registrar / Sincronizar ahora", cut.Markup);
    }

    [Fact]
    public void SelfHostedMode_HidesTheSellerDataWarning_WhenDataIsComplete()
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(f => f.IsSelfHosted).Returns(true);

        var client = new Mock<IFederationClient>();
        client.Setup(c => c.GetStatusAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FederationStatusDto
            {
                IsSelfHosted = true,
                Enabled = true,
                CloudEndpoint = "https://api.arggonstores.com",
                PublicStorefrontUrl = "https://mi-almacen.ejemplo.com/storefront/mi-almacen",
                IsRegistered = false
            });

        Services.AddSingleton(flags.Object);
        Services.AddSingleton(client.Object);

        var cut = Render<CloudFederationSettingsSection>();

        cut.WaitForAssertion(() => Assert.Contains("Registro en la nube oficial", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='federation-seller-data-warning']"));
    }
}
