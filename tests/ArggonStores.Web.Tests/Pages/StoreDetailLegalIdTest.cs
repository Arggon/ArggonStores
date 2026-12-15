using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

public class StoreDetailLegalIdTest : BunitContext
{
    private readonly Mock<IMarketplaceClientService> _marketplaceService = new();

    public StoreDetailLegalIdTest()
    {
        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton<ILogger<StoreDetail>>(NullLogger<StoreDetail>.Instance);
    }

    private void SetupStore(PublicStoreDto store) =>
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync(store.Subdomain, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PublicStoreDto>(store, false, false, null));

    private static PublicStoreDto Store(string subdomain) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Mi Tienda",
        Subdomain = subdomain,
        Address = "Av. Siempreviva 742"
    };

    [Fact]
    public async Task RendersLegalNameCuitAndAddress_WhenStoreHasThem()
    {
        var store = Store("mi-tienda") with
        {
            LegalName = "Mi Tienda S.R.L.",
            Cuit = "30-71234567-8"
        };
        SetupStore(store);

        var cut = Render<StoreDetail>(p => p.Add(x => x.Subdomain, "mi-tienda"));
        await Task.Yield();
        cut.Render();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='store-legal-id']")));
        var block = cut.Find("[data-testid='store-legal-id']");
        Assert.Contains("Datos del proveedor", block.TextContent);
        Assert.Contains("Mi Tienda S.R.L.", block.TextContent);
        Assert.Contains("30-71234567-8", block.TextContent);
        Assert.Contains("Av. Siempreviva 742", block.TextContent);
        Assert.Contains("Ley 24.240 art. 4", block.TextContent);
    }

    [Fact]
    public async Task FallsBackToStoreName_WithoutInventingTaxData()
    {
        SetupStore(Store("mi-tienda"));

        var cut = Render<StoreDetail>(p => p.Add(x => x.Subdomain, "mi-tienda"));
        await Task.Yield();
        cut.Render();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='store-legal-id']")));
        var block = cut.Find("[data-testid='store-legal-id']");
        Assert.Contains("Mi Tienda", block.TextContent);
        Assert.DoesNotContain("CUIT", block.TextContent);
    }

    [Fact]
    public async Task RendersCuitAndExternalCatalogLink_ForFederatedStoreWithCuit()
    {
        var store = new PublicStoreDto
        {
            Id = Guid.NewGuid(),
            Name = "Almacén Federación",
            Subdomain = "almacen-fed",
            Address = "San Martín 250",
            Email = "hola@almacen-fed.ejemplo.com",
            Cuit = "30712345671",
            IsFederated = true,
            ExternalStorefrontUrl = "https://fed.ejemplo.com/storefront/almacen-fed"
        };
        SetupStore(store);

        var cut = Render<StoreDetail>(p => p.Add(x => x.Subdomain, "almacen-fed"));
        await Task.Yield();
        cut.Render();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='store-legal-id']")));
        var block = cut.Find("[data-testid='store-legal-id']");
        Assert.Contains("Almacén Federación", block.TextContent);
        Assert.Contains("30712345671", block.TextContent);
        Assert.Contains("San Martín 250", block.TextContent);
        Assert.Contains("hola@almacen-fed.ejemplo.com", cut.Markup);

        var catalogLink = cut.FindAll("a").Single(a => a.TextContent.Contains("Explorar productos"));
        Assert.Equal("https://fed.ejemplo.com/storefront/almacen-fed", catalogLink.GetAttribute("href"));
        Assert.Equal("_blank", catalogLink.GetAttribute("target"));
        Assert.Equal("noopener", catalogLink.GetAttribute("rel"));
    }

    [Fact]
    public async Task RendersOtherFieldsGracefully_ForFederatedStoreWithoutCuit()
    {
        var store = new PublicStoreDto
        {
            Id = Guid.NewGuid(),
            Name = "Despensa Legacy",
            Subdomain = "despensa-legacy",
            Address = "Belgrano 10",
            Email = "hola@legacy.test",
            Cuit = null,
            IsFederated = true,
            ExternalStorefrontUrl = "https://legacy.ejemplo.com/storefront/despensa-legacy"
        };
        SetupStore(store);

        var cut = Render<StoreDetail>(p => p.Add(x => x.Subdomain, "despensa-legacy"));
        await Task.Yield();
        cut.Render();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='store-legal-id']")));
        var block = cut.Find("[data-testid='store-legal-id']");
        Assert.Contains("Despensa Legacy", block.TextContent);
        Assert.Contains("Belgrano 10", block.TextContent);
        Assert.DoesNotContain("CUIT", block.TextContent);
        Assert.Contains("hola@legacy.test", cut.Markup);
    }
}
