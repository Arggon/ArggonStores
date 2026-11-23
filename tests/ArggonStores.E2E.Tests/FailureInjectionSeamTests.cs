using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;




















[Trait("Category", "E2E")]
public sealed class FailureInjectionSeamTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string DashboardApiPattern = "**/api/dashboard/**";
    private const string OrdersApiPattern = "**/api/storefront/orders**";
    private const string StorefrontProductsApiPattern = "**/api/storefront/products**";

    private static readonly TimeSpan DefaultTimeout = E2EAppHostFixture.AssertionTimeout;

    private string StoreUrl => PosBaseUrl.TrimEnd('/') + "/storefront/principal";

    private static float TimeoutMs => (float)DefaultTimeout.TotalMilliseconds;







    [Fact]
    public async Task Dashboard_ApiAbortedOnReload_ShowsFailureCopyAndRecoversOnRetry()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();



        await HardLoadAuthenticatedPageAsync("/inventory");
        await Expect(Page.GetByText("Total SKU")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        await ArmRouteAbortAsync(DashboardApiPattern);
        await ReloadToFreshQueryStateAsync();

        var failureState = await ExpectAnyTestidVisibleAsync("dashboard-load-error", "dashboard-load-failed");
        await Expect(Page.GetByTestId("dashboard-retry")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        await DisarmRouteAbortAsync(DashboardApiPattern);
        await Page.GetByTestId("dashboard-retry").ClickAsync();
        await Expect(failureState).ToBeHiddenAsync(new() { Timeout = TimeoutMs });
        await Expect(Page.GetByText("Total SKU")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
    }













    [Fact]
    public async Task Orders_ApiAbortedOnLoad_ShowsFailureCopyAndRecoversOnRetry()
    {
        await ConfigureApiBaseUrlAsync();
        await ArmRouteAbortAsync(OrdersApiPattern);
        await HardLoadAuthenticatedPageAsync("/inventory/orders");

        var failureState = await ExpectAnyTestidVisibleAsync("orders-load-error", "orders-load-failed");
        await Expect(Page.GetByTestId("orders-retry")).ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        await DisarmRouteAbortAsync(OrdersApiPattern);
        await Page.GetByTestId("orders-retry").ClickAsync();
        await Expect(failureState).ToBeHiddenAsync(new() { Timeout = TimeoutMs });
        await Expect(Page.GetByTestId("orders-loading")).ToBeHiddenAsync(new() { Timeout = TimeoutMs });
        await Expect(Page.GetByTestId("orders-kpi-total")
            .Or(Page.GetByText("No hay pedidos"))).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
    }






    [Fact]
    public async Task StorefrontCatalog_ApiAbortedOnLoad_ShowsFailureCopyAndRecoversOnRetry()
    {
        await ConfigureApiBaseUrlAsync();
        await ArmRouteAbortAsync(StorefrontProductsApiPattern);
        await Page.GotoAsync(StoreUrl);
        await WaitForBlazorInteractiveAsync();

        var retry = Page.GetByTestId("storefront-retry-products");
        await Expect(retry).ToBeVisibleAsync(new() { Timeout = TimeoutMs });
        await Expect(Page.GetByText("Ocurrió un problema al cargar el catálogo"))
            .ToBeVisibleAsync(new() { Timeout = TimeoutMs });

        await DisarmRouteAbortAsync(StorefrontProductsApiPattern);
        await retry.ClickAsync();
        await Expect(Page.Locator("article[data-testid^=\"storefront-product-\"]").First)
            .ToBeVisibleAsync(new() { Timeout = TimeoutMs });
    }
}
