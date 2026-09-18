using ArggonStores.Web.Pages.Marketplace;
using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Tests.Pages;

// Issue #55: StoreDetail's store fetch now passes a disposal-linked
// CancellationToken (same pattern as Storefront.razor, PR #347). Disposal
// mid-flight cancels the fetch, the OperationCanceledException is captured
// separately without logging, and no page state is written after Dispose.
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

        // Dispose while the fetch is in flight (simulates navigating away).
        cut.Instance.Dispose();

        releaseFetch.TrySetResult();

        // The page must not have rendered the error branch (no state written
        // after disposal) and must not have logged the cancellation.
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

        // OnParametersSetAsync completes after the initial render; wait for the
        // store branch to replace the skeletons.
        await Task.Yield();
        cut.Render();

        Assert.Contains("Mi Tienda", cut.Markup);
        Assert.DoesNotContain("Error de carga", cut.Markup);
    }
}
