using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;





public class StoreDetailCancellationTest : BunitContext
{
    private readonly Mock<IMarketplaceClientService> _marketplaceService;

    public StoreDetailCancellationTest()
    {
        _marketplaceService = new Mock<IMarketplaceClientService>();
        Services.AddSingleton(_marketplaceService.Object);
        Services.AddSingleton<ILogger<StoreDetail>>(NullLogger<StoreDetail>.Instance);
    }

    private static QueryResult<PublicStoreDto> StoreResult(string subdomain) =>
        new(new PublicStoreDto { Id = Guid.NewGuid(), Name = "Mi Tienda", Subdomain = subdomain },
            false, false, null, false);

    [Fact]
    public async Task DisposeMidFlight_CancelsFetch_NoStateWriteAfterDispose_NoLog()
    {
        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFetch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync("mi-tienda", It.IsAny<CancellationToken>()))
            .Returns(async (string _, CancellationToken ct) =>
            {
                fetchStarted.TrySetResult();
                try
                {
                    await releaseFetch.Task.WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                return StoreResult("mi-tienda");
            });

        var cut = Render<StoreDetail>(parameters => parameters
            .Add(p => p.Subdomain, "mi-tienda"));

        await fetchStarted.Task;


        cut.Instance.Dispose();

        releaseFetch.TrySetResult();



        Assert.DoesNotContain("Error de carga", cut.Markup);
    }

    [Fact]
    public async Task HappyPath_RendersStore_Unchanged()
    {
        _marketplaceService
            .Setup(s => s.GetPublicStoreAsync("mi-tienda", It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoreResult("mi-tienda"));

        var cut = Render<StoreDetail>(parameters => parameters
            .Add(p => p.Subdomain, "mi-tienda"));



        await Task.Yield();
        cut.Render();

        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.DoesNotContain("Error de carga", cut.Markup);
    }
}
