using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

// E2E proof for the failure-injection seam (task-e2e-failure-injection-seam,
// follow-up from bug-misleading-failure-states): the route-interception helpers
// on PlaywrightPageTestBase abort a surface's backing API, let the honest
// failure copy render, then restore the route and walk the surface's own retry
// affordance back to recovery. bUnit cannot fail a page's HTTP call — the
// misleading-failure-states bugs lived exactly where only a real failed fetch
// reaches — so the seam is proven on one shipped failure-copy surface per
// merged fix:
//
//   - Dashboard /inventory (PR #597): dashboard-load-error/-failed + dashboard-retry
//   - Orders /inventory/orders (PR #555): orders-load-error/-failed + orders-retry
//   - Storefront catalog (PR #532): storefront-retry-products
//
// All three share the flow arm → load → assert error + retry testids → disarm →
// click retry → assert recovery. The abort is a transport-level failure, which
// the WASM query cache turns into an IsError result after its retries are
// exhausted (no exception reaches the pages), so the QueryResult-failure branch
// is the one that renders — the exception-path testids stay in the union
// assertions because both branches are honest failure states sharing the retry.
[Trait("Category", "E2E")]
public sealed class FailureInjectionSeamTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string DashboardApiPattern = "**/api/dashboard/**";
    private const string OrdersApiPattern = "**/api/storefront/orders**";
    private const string StorefrontProductsApiPattern = "**/api/storefront/products**";

    private static readonly TimeSpan DefaultTimeout = E2EAppHostFixture.AssertionTimeout;

    private string StoreUrl => PosBaseUrl.TrimEnd('/') + "/storefront/principal";

    private static float TimeoutMs => (float)DefaultTimeout.TotalMilliseconds;

    // Dashboard (PR #597): abort the stats API and hard-reload an authenticated
    // manager session. The reload restarts the WASM runtime — a fresh
    // QueryCacheService must really re-fetch into the armed abort — and the
    // dashboard swaps its spinner for the failure copy with "Reintentar".
    // Restoring the route and clicking the surface's own retry button re-runs
    // LoadStatsAsync and the stats grid returns.
    [Fact]
    public async Task Dashboard_ApiAbortedOnReload_ShowsFailureCopyAndRecoversOnRetry()
    {
        await ConfigureApiBaseUrlAsync();
        await SignInViaApiAsync();

        // Healthy baseline: the stats grid renders while the API answers, so the
        // failure state below is attributable to the injected abort alone.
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

    // Orders (PR #555): arm the abort before the FIRST document load, proving the
    // seam also injects on initial boot (the orders fetch fails from its very
    // first attempt). Recovery re-runs LoadOrders with the route restored. The
    // recovery signal must be database-state-agnostic (bug-orders-seam-e2e-assumes-an-
    // order-free-database): the E2E fixture shares ONE stack (and its Postgres data
    // volume survives reruns via container reuse), so earlier order-placing tests can
    // leave orders behind — recovery then renders the orders table instead of the
    // genuinely-empty copy, and both only render on a SUCCESSFUL load (failed and
    // in-flight loads never reach either branch; the misleading "No hay pedidos"
    // while loading or failed is exactly what PR #555 removed). Seeing the KPI band
    // (non-empty DB) or the empty copy (order-free DB), with the failure state and
    // the loading spinner gone, IS the positive recovery signal.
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

    // Storefront catalog (PR #532): abort the anonymous products list and the
    // catalog grid swaps its degraded blank state for the recoverable error
    // EmptyState with "Reintentar" (failed results are never cached, so the
    // retry genuinely re-fetches). Recovery is the product grid swapping back in
    // from the deterministic seed (~51 products).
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
