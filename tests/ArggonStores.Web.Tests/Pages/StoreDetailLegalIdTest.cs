using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// Public store page (marketplace) shows the merchant legal identification
/// (Ley 24.240 art. 4; consumer e-commerce gates) from the store's own fiscal
/// profile — and degrades to the store name without inventing missing fields.
/// </summary>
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
            .ReturnsAsync(new QueryResult<PublicStoreDto>(store, false, false, null, false));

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
}
