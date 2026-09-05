using ArggonStores.Web.Layouts;
using ArggonStores.Web.Services.Abstractions;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class ManagerLayoutTest : BunitContext
{
    private const string Subdomain = "mi-tienda";
    private readonly Guid _storeId = Guid.NewGuid();

    private Mock<IAuthState> AuthMock()
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(true);
        auth.SetupGet(a => a.IsManager).Returns(true);
        auth.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        auth.SetupGet(a => a.User).Returns(new UserDto { Username = "gerente", FullName = "Gerente Test" });
        auth.Setup(a => a.InitializeAsync()).Returns(Task.CompletedTask);
        return auth;
    }

    private static Mock<IStoreCrudService> StoreMock(string? subdomain)
    {
        var store = new Mock<IStoreCrudService>();
        var data = subdomain is null
            ? null
            : new StoreDto { Id = Guid.NewGuid(), Name = "Test Store", Subdomain = subdomain };
        store
            .Setup(s => s.GetStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreDto>(data, isLoading: false, isError: false, error: null, isStale: false));
        return store;
    }

    private static Mock<IBarcodeScanService> BarcodeMock()
    {
        var barcode = new Mock<IBarcodeScanService>();
        barcode.Setup(b => b.StartListeningAsync(It.IsAny<int>(), It.IsAny<int>())).Returns(Task.CompletedTask);
        barcode.Setup(b => b.StopListeningAsync()).Returns(Task.CompletedTask);
        return barcode;
    }

    private static Mock<IFeatureFlags> FlagMock(bool enabled)
    {
        var flags = new Mock<IFeatureFlags>();
        flags.SetupGet(x => x.IsMarketplaceEnabled).Returns(enabled);
        return flags;
    }

    [Fact]
    public void MarketplaceEnabled_WithSubdomain_RendersVerEcommerceLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<ManagerLayout>();

        var link = Assert.Single(cut.FindAll($"a[href=\"/marketplace/stores/{Subdomain}\"]"));
        Assert.Contains("Ver Ecommerce", link.TextContent);
    }

    [Fact]
    public void MarketplaceDisabled_WithSubdomain_OmitsLink_AndRendersWithoutRedirect()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(Subdomain).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: false).Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/\"]"));
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Fact]
    public void MarketplaceEnabled_WithoutSubdomain_OmitsVerEcommerceLink()
    {
        Services.AddSingleton(AuthMock().Object);
        Services.AddSingleton(StoreMock(null).Object);
        Services.AddSingleton(BarcodeMock().Object);
        Services.AddSingleton(FlagMock(enabled: true).Object);

        var cut = Render<ManagerLayout>();

        Assert.Empty(cut.FindAll("a[href*=\"/marketplace\"]"));
        Assert.DoesNotContain("Ver Ecommerce", cut.Markup);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }
}
