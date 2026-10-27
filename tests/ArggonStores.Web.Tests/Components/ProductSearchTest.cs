using Microsoft.Extensions.DependencyInjection;
using ArggonStores.Shared.Products;
using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.Time.Testing;
using static ArggonStores.Web.Tests.Common.CatalogTestFixtures;

namespace ArggonStores.Web.Tests.Components;

public class ProductSearchTest : BunitContext
{
    private readonly Mock<IProductService> _productService;
    private readonly Mock<ICategoryService> _categoryService;
    private readonly Mock<IBarcodeScanService> _barcodeScanService;
    private readonly FakeTimeProvider _time = new();
    private readonly BunitJSModuleInterop _outsidePointer;

    public ProductSearchTest()
    {
        _productService = new Mock<IProductService>();
        _categoryService = new Mock<ICategoryService>();
        _barcodeScanService = new Mock<IBarcodeScanService>();

        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success<List<CategoryListDto>>(new List<CategoryListDto>()));

        Services.AddSingleton(_productService.Object);
        Services.AddSingleton(_categoryService.Object);
        Services.AddSingleton(_barcodeScanService.Object);
        // bug-webtests-full-suite-flakes-under-load: the component's 300 ms search
        // debounce used a raw wall-clock timer, so every result-expecting test raced
        // the machine (a starved test thread could lose 300 ms between two adjacent
        // statements). The component now debounces through the injected TimeProvider
        // (SearchDebounceScheduler, same seam as Inventory/SalesHistory/Storefront),
        // and tests drive the quiet period with FireDebounce() — no wall clock.
        Services.AddSingleton<TimeProvider>(_time);
        // Outside-click dismissal (designer P2 fix) registers a document pointerdown
        // listener through js/outsidePointer.js while the popup is open.
        _outsidePointer = JSInterop.SetupModule("./js/outsidePointer.js");
        _outsidePointer.SetupVoid("register", _ => true).SetVoidResult();
        _outsidePointer.SetupVoid("unregister", _ => true).SetVoidResult();
    }

    /// <summary>Simulates a pointerdown outside #pos-product-search-root: the JS
    /// listener calls the component's [JSInvokable] OnOutsidePointerDown.</summary>
    private static Task PointerDownOutsideAsync(IRenderedComponent<ProductSearch> cut)
        => cut.InvokeAsync(() => cut.Instance.OnOutsidePointerDown());

    // The seam known to have been scheduled by the most recent keystroke; tracks
    // delivery across multiple FireDebounceAsync calls within one test.
    private Task? _knownSeam;

    /// <summary>Waits for the most recent keystroke's handler to be DELIVERED (the
    /// component's debounce seam is reassigned synchronously inside the handler —
    /// under full-suite load bUnit can post the handler and run it after Input()
    /// returned), then drives the fake clock past the 300 ms debounce quiet period
    /// (bug-webtests-full-suite-flakes-under-load).</summary>
    private async Task FireDebounceAsync(IRenderedComponent<ProductSearch> cut)
    {
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => { },
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _time.Advance(TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public void Renders_SearchInputAndCategoryDropdown()
    {
        var cut = Render<ProductSearch>();

        Assert.NotNull(cut.Find("#pos-product-search"));
        Assert.NotNull(cut.Find("select"));
    }

    [Fact]
    public void LoadsCategories_OnInitialized()
    {
        Render<ProductSearch>();

        _categoryService.Verify(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // Initial-lifecycle failure (a fetch at component init, not a posted-user
    // event): the component deliberately swallows the category failure, and the
    // placeholder-only dropdown is the surface of a failure, a successful-empty
    // load and an unconfigured default stub alike — the old bare children count
    // never positively observed the failure path (the old shape passed with the
    // method-level failing setup dropped; the constructor's default successful-
    // empty stub still served the fetch). Delivery is the lifecycle-queued
    // render, not keystroke machinery: observe the settled surface through the
    // load-tolerant wait floor (TestSuiteTiming-backed WaitForAssertion), pin
    // that the single option is the placeholder itself, and prove the fetch ran
    // exactly once — a dropped OnInitializedAsync fetch would leave the same
    // placeholder-only surface and otherwise pass.
    [Fact]
    public void CategoryLoadFailure_ShowsEmptyDropdown()
    {
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("DB error"));

        var cut = Render<ProductSearch>();

        cut.WaitForAssertion(
            () =>
            {
                var select = cut.Find("select");
                var only = Assert.Single(select.Children);
                Assert.Equal("", only.GetAttribute("value"));
            });

        _categoryService.Verify(
            s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SearchInput_TriggersDebouncedSearch()
    {
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));
    }

    // task-pos-input-edge-polish (I2): fast typing must never be swallowed by the
    // debounce path. Every keystroke re-reads the input's full value into the bound
    // term and reschedules the quiet period, and the fired query reads the live
    // term — so exactly one search runs after the burst and it reflects the LAST
    // typed value. Pins the guarantee the SearchDebounceScheduler port (PR #570)
    // restored over the old raw-timer debounce; keystroke delivery is observed with
    // the DebounceScheduleSync convention so the schedule arithmetic holds under
    // full-suite load (bug-webtests-full-suite-flakes-under-load).
    [Fact]
    public async Task RapidKeystrokes_SingleQueryReflectsLastTypedValue()
    {
        var searchedTerms = new List<string?>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<int, int, string?, string?, CancellationToken>((_, _, search, _, _) => searchedTerms.Add(search))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() },
                false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        // Three fast keystrokes, each observed to be delivered (the debounce seam
        // reassigned) before the next one — a burst must collapse into ONE query
        // carrying every typed character.
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("a"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("ab"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("abc"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);

        // The quiet period elapses once, after the last keystroke.
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        var inputAfterSearch = cut.Find("#pos-product-search");
        Assert.Multiple(
            () => Assert.Equal(new[] { "abc" }, searchedTerms),
            () => Assert.Equal("abc", inputAfterSearch.GetAttribute("value")),
            () => Assert.DoesNotContain("Buscando", cut.Markup));
    }

    // bug-productsearchtest-sync-asserts-still-race-posted-handlers: the @oninput
    // handler and the debounce quiet period both live behind the renderer's sync
    // context — under full-suite load the synchronous assert could run before the
    // handler even fired the fetch, so "Buscando" was asserted against a surface
    // that had not started loading yet. Same fix family as the Escape paths
    // (PR #635): drive the debounce seam, then observe the loading render through
    // the load-tolerant wait floor (same idiom as the WhileLoading sibling).
    [Fact]
    public async Task SearchLoading_ShowsBuscando()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));
    }

    [Fact]
    public async Task SearchResults_ShowsProductList()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto>
            {
                MakeProduct(name: "Apple", price: 1.5m),
                MakeProduct(name: "Banana", price: 2m),
            }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));
    }

    [Fact]
    public async Task UnitResult_RendersPriceWithUnitTag()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Cola 1.5l", price: 1.99m, unitType: "Unit") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("cola");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("$1,99 / Unidad", cut.Markup));
    }

    [Fact]
    public async Task WeightResult_RendersPriceWithKgTag()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Tomate", price: 3.50m, unitType: "Weight") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("tomate");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("$3,50 / KG", cut.Markup));
    }

    [Fact]
    public async Task OutOfStockResult_HasAriaDisabledAndNoDisabledAttribute()
    {
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        var result = cut.Find($"[data-testid='product-result-{outOfStockId}']");

        Assert.False(result.HasAttribute("disabled"));
        Assert.Equal("true", result.GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task OutOfStockResult_KeyboardEnter_ShowsStockToastAndDoesNotSelect()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

        Assert.Contains("Test Product", cut.Markup);
        Assert.Null(selectedProduct);
    }

    [Fact]
    public async Task OutOfStockResult_Click_ShowsStockToastAndDoesNotSelect()
    {
        ProductDto? selectedProduct = null;
        ProductDto? weightProduct = null;
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p))
            .Add(c => c.OnWeightRequired, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => weightProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.Find($"[data-testid='product-result-{outOfStockId}']").Click();

        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

        Assert.Contains("Test Product", cut.Markup);
        Assert.Null(selectedProduct);
        Assert.Null(weightProduct);
    }

    [Fact]
    public async Task OutOfStockResult_RepeatedTrigger_RecreatesToastInstance()
    {
        ProductDto? selectedProduct = null;
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        var result = cut.Find($"[data-testid='product-result-{outOfStockId}']");

        result.Click();
        cut.WaitForAssertion(
            () => Assert.Contains("Producto sin stock", cut.Markup));

        var firstToastInstance = cut.FindComponents<Toast>().Single().Instance;

        result.Click();

        cut.WaitForAssertion(
            () => Assert.NotSame(firstToastInstance, cut.FindComponents<Toast>().Single().Instance));

        Assert.Null(selectedProduct);
    }

    // The zero-stock refusal is raised to the consumer (Checkout converges the cart
    // line's snapshot with the row's fresh data, task-snapshot-refresh-upfront-paths)
    // while selection still never happens; the search toast stays this component's
    // own surface (one message per path).
    [Fact]
    public async Task OutOfStockResult_Click_InvokesOnOutOfStock_AndDoesNotSelect()
    {
        ProductDto? refused = null;
        ProductDto? selectedProduct = null;
        var outOfStockId = Guid.NewGuid();
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(id: outOfStockId, stock: 0) }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto pr) => selectedProduct = pr))
            .Add(c => c.OnOutOfStock, EventCallback.Factory.Create<ProductDto>(this, (ProductDto pr) => refused = pr)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.Find($"[data-testid='product-result-{outOfStockId}']").Click();

        cut.WaitForAssertion(
            () => Assert.NotNull(refused));
        Assert.Equal(outOfStockId, refused!.Id);
        Assert.Null(selectedProduct);
        Assert.Contains("Producto sin stock", cut.Markup);
    }

    [Fact]
    public async Task NoResults_ShowsNotFound()
    {
        var empty = new PaginatedResponse<ProductDto> { Items = new List<ProductDto>().AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(empty, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("unknown");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));
    }

    // bug-pos-scan-stale-search-dropdown: the scanner's first two keystrokes
    // reach the focused search input before barcode.js classifies the burst. The
    // module reverts the DOM value, but Blazor's bound term — and the results
    // fetched for that leaked prefix — stayed stale, so the dropdown kept
    // covering the cart and swallowing clicks. An accepted scan resets the
    // search surface; nothing stale may remain.
    [Fact]
    public async Task ScanWhileSearchFocused_ClearsLeakedTermAndResultsDropdown()
    {
        var products = new PaginatedResponse<ProductDto>
        {
            Items = new List<ProductDto> { MakeProduct(name: "Baguette") }.AsReadOnly()
        };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        // The leaked burst characters produced results for "60".
        input.Input("60");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.True(
            string.IsNullOrEmpty(cut.Find("#pos-product-search").GetAttribute("value")),
            "the leaked scan prefix must not remain in the search input");
    }

    // The scan must also cancel the pending debounce: otherwise the leaked prefix
    // issues its query after the scan and re-opens the dropdown over the cart.
    [Fact]
    public async Task ScanWhileSearchFocused_CancelsDebouncedSearchForLeakedPrefix()
    {
        var searches = 0;
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                searches++;
                return new QueryResult<PaginatedResponse<ProductDto>>(
                    new PaginatedResponse<ProductDto>
                    {
                        Items = new List<ProductDto> { MakeProduct() }.AsReadOnly()
                    },
                    false, false, null, false);
            });

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        // bug-productsearchtest-sync-asserts-still-race-posted-handlers: the scan
        // Raise below runs synchronously on the test thread while the keystroke's
        // @oninput handler is posted through the renderer's sync context — under
        // full-suite load the Raise could beat the handler and schedule the "60"
        // debounce AFTER the cancellation, flipping the very ordering this test
        // pins. Observe the keystroke's delivery (the debounce seam reassigned)
        // before the scan arrives (same family fix as the Escape paths, PR #635).
        _knownSeam = await DebounceScheduleSync.ScheduleWithDeliveryAsync(
            () => input.Input("60"),
            () => cut.Instance.SearchDebounceTaskForTests,
            known: _knownSeam);

        _barcodeScanService.Raise(s => s.BarcodeScanned += null, null, "6001234567895");

        // Drive the fake clock past the 300 ms quiet period: the scan cancelled the
        // pending debounce (CancelPendingLoad keeps the cancelled task visible
        // through the seam, so FireDebounceAsync's changed-reference observation is
        // not applicable here — the advance is a plain clock move), the leaked
        // prefix never issues a query, and a regression dropping the cancellation
        // would fire it on this advance and fail the query-count assert below.
        // Awaiting the seam (bounded by DebounceSeamAwait) proves the cancelled
        // debounce reached quiescence — no wall clock
        // (bug-webtests-full-suite-flakes-under-load; the previous fixed 500 ms
        // wait raced a starved test thread against the old raw timer, which could
        // fire mid-starvation and fetch for "60").
        _time.Advance(TimeSpan.FromMilliseconds(300));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        // The scan handler's StateHasChanged is fire-and-forget: wait for the queued
        // render to land before asserting the surface cleared (same idiom as the
        // ClearsLeakedTermAndResultsDropdown sibling).
        cut.WaitForAssertion(() => Assert.DoesNotContain("Buscando", cut.Markup));
        Assert.Equal(0, searches);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
    }

    // bug-productsearch-escape-test-flakes-under-full-suite-load: this Escape path
    // typed and pressed Escape with no debounce-seam delivery, and its single
    // assertion was also vacuous — it never advanced the fake clock, so no results
    // were ever fetched and "Test Product" was absent no matter what Escape did.
    // Under full-suite load the posted @oninput/@onkeydown handlers could land
    // after the test's own statements (engineering.md §"Debounce tests and the
    // fake clock"). Now it follows the file's delivery idiom: the keystroke's
    // handler is observed through the debounce seam before the clock moves, the
    // fetch is driven to quiescence and asserted on screen, and the Escape
    // keydown's queued dismissal render is awaited through the load-tolerant wait
    // floor instead of raced.
    // task-pos-search-suggestions-dismiss: the assertion flipped with the owner
    // decision (2026-10-19) — Escape no longer clears the search (spec
    // keyboard-navigation-060, "Escape dismisses search suggestions"); it hides
    // the popup while the term and the already-fetched results survive.
    [Fact]
    public async Task KeyboardNavigation_Escape_HidesSuggestions_AndKeepsTerm()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        // The whole popup surface is gone (listbox and, since the designer P2 fix,
        // no overlay exists at all), the combobox reports collapsed, and the term — plus the fetched
        // results in memory — survives for the next focus/keystroke.
        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));
    }

    // bug-pos-escape-zero-result-search (spec keyboard-navigation-060): Escape
    // must hide the dropdown even when the search returned nothing — the
    // dropdown's "no results" state may not survive Escape. With the dismissal
    // behavior (task-pos-search-suggestions-dismiss) the TERM survives: only the
    // popup surface hides, the zero-result copy hides with it.
    [Fact]
    public async Task KeyboardNavigation_Escape_ZeroResults_HidesSuggestions_AndKeepsTerm()
    {
        var empty = new PaginatedResponse<ProductDto> { Items = new List<ProductDto>().AsReadOnly() };
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(empty, false, false, null, false));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("zzz-no-match");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // bug-productsearch-escape-test-flakes-under-full-suite-load: the keydown
        // handler and its dismissal render are posted through the renderer's sync
        // context — under load they can land after the test's next statement, so
        // observe the queued render through the wait floor instead of racing it.
        cut.WaitForAssertion(
            () => Assert.DoesNotContain("No se encontraron productos", cut.Markup));

        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        // Escape must keep the search term on a zero-result search.
        Assert.Equal("zzz-no-match", input.GetAttribute("value"));
    }

    // bug-pos-escape-zero-result-search (spec keyboard-navigation-060): Escape
    // must hide a still-loading search's dropdown. task-pos-search-suggestions-
    // dismiss changed what happens next: dismissal invalidates NOTHING (no
    // ResetSearch on Esc), so the in-flight response lands and fills the
    // preserved results — but it must not resurrect the dismissed popup.
    [Fact]
    public async Task KeyboardNavigation_Escape_WhileLoading_HidesSuggestions_AndKeepsTerm()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("slow-term");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // bug-productsearch-escape-test-flakes-under-full-suite-load: same posted-
        // handler delivery as the other Escape paths — the dismissal render lands on
        // the renderer's sync context, so observe it through the wait floor before
        // asserting the hidden surface.
        cut.WaitForAssertion(
            () => Assert.DoesNotContain("Buscando", cut.Markup));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        // Escape must keep the search term while the search is still loading.
        Assert.Equal("slow-term", input.GetAttribute("value"));

        // The pending response lands after Escape: unlike the old ResetSearch-on-Esc
        // path, the version guard does not discard it — the results are preserved in
        // memory for the re-show. Awaiting the seam (bounded by DebounceSeamAwait)
        // runs the continuation to quiescence — no wall clock
        // (bug-webtests-full-suite-flakes-under-load) — and the dismissed popup must
        // stay hidden despite the now-arrived results.
        tcs.SetResult(new QueryResult<PaginatedResponse<ProductDto>>(
            new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct() }.AsReadOnly() },
            false, false, null, false));
        await cut.Instance.SearchDebounceTaskForTests.AwaitSeam();

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.DoesNotContain("Test Product", cut.Markup);
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.Equal("slow-term", input.GetAttribute("value"));
    }

    // ---- Suggestions dismissal (task-pos-search-suggestions-dismiss) ---------
    // spec product-search-084 owns dismissal/re-show: outside click hides the
    // popup (term + fetched results preserved, no refetch on re-show), refocus
    // re-shows without a keystroke, typing re-opens through the unchanged
    // debounced flow, and a dismissed combobox honestly reports collapsed with
    // the arrow-key highlight reset. The Escape key itself stays specified by
    // spec keyboard-navigation-060 (covered by the KeyboardNavigation_Escape_*
    // tests above).

    // Outside click → hidden, term + results kept, refocus → re-shown with NO
    // second fetch (the results were never dropped).
    [Fact]
    public async Task OutsideClick_HidesSuggestions_KeepsTermAndResults_NoRefetchOnRefocus()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        // Positive control: the outside-pointer listener is registered while open.
        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["register"]));

        await PointerDownOutsideAsync(cut);

        cut.WaitForAssertion(
            () =>
            {
                Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
                Assert.Single(_outsidePointer.Invocations["unregister"]);
            });
        Assert.Equal("test", input.GetAttribute("value"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));

        // Re-show: refocusing alone brings the preserved results back, no keystroke.
        input.Focus();

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        // No refetch on re-show — exactly the original debounced search ran.
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Escape-dismissed suggestions re-show on refocus alone — no keystroke, no
    // refetch (spec product-search-084; the Esc key itself: keyboard-navigation-060).
    [Fact]
    public async Task Refocus_ReshowsEscDismissedSuggestions_WithoutKeystrokeOrRefetch()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        input.Focus();

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // A keystroke while dismissed re-opens the popup immediately and runs the
    // unchanged debounced search through the TimeProvider seam (300 ms quiet
    // period, version guard — FireDebounceAsync, no wall clock).
    [Fact]
    public async Task TypingAfterDismiss_ReopensSuggestions_AndSearchesDebounced()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        // The keystroke re-opens the popup right away (loading surface), before
        // the debounce fires.
        input.Input("test2");
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));

        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("test2", input.GetAttribute("value"));
        // One fetch for the original keystroke, one for the post-dismiss keystroke.
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    // Dismissed = collapsed for ARIA, with a non-empty term, through both dismiss
    // routes (Esc and outside click); the arrow-key highlight resets on dismiss so
    // re-showing announces no stale active option.
    [Fact]
    public async Task Dismissed_ComboboxReportsCollapsed_WithNonEmptyTerm_AndHighlightResets()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        // Positive control: expanded with an active descendant.
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));

        // Route 1 — Escape: collapsed, no controls target, highlight gone, term kept.
        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Equal("test", input.GetAttribute("value"));

        // Re-show, then route 2 — outside click: same collapsed honesty, and the
        // restored popup carries no stale highlight.
        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-activedescendant"));

        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Equal("test", input.GetAttribute("value"));
    }

    // Review round (task-pos-search-suggestions-dismiss): dismissal preserves the
    // results in memory, so ↑/↓/Enter must be inert while the popup is closed —
    // Esc → ArrowDown → Enter used to highlight an invisible row and select it
    // into the cart through OnProductSelect. Delivery honesty: bUnit posts the
    // keydown handlers, so the claims are asserted both immediately (surface) and
    // again after the refocus below — the focus event is queued after the four
    // keys, and observing the re-show proves they all ran.
    [Fact]
    public async Task Dismissed_ArrowKeysAndEnter_AreInert_NoInvisibleSelection()
    {
        ProductDto? selectedProduct = null;
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));

        // Arrows and Enter while dismissed: no highlight appears, nothing is
        // selected — the preserved results are unreachable from the keyboard.
        // Sequence ends on ↓ so the pre-fix index would be 0: without the inert
        // gate Enter would select the invisible first row (negative control:
        // reverting the gate makes this test fail on OnProductSelect).
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[aria-selected='True'], [aria-selected='true']"));
        Assert.Null(selectedProduct);

        // Delivery control + the (b) claim: once the queued refocus re-shows the
        // popup, the four keys above have provably been processed — and still
        // nothing was selected, with no stale highlight carried into the re-show.
        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.Null(selectedProduct);
        Assert.False(input.HasAttribute("aria-activedescendant"));
    }

    // A re-shown popup never carries a stale highlight: a highlight set while the
    // popup was open is dropped by dismissal, so the restored surface highlights
    // nothing (spec product-search-084; Escape key: keyboard-navigation-060).
    [Fact]
    public async Task RefocusReShow_CarriesNoStaleHighlight()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        // Positive control: the highlight exists while the popup is open.
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));

        input.Focus();
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-activedescendant"));
    }

    // Decision recorded on the review round: a category filter change is a
    // deliberate new query on the search box — it re-shows dismissed suggestions
    // with the fresh results (spec product-search-084 re-show triggers: refocus,
    // any keystroke, category filter change), through the unchanged debounce seam.
    [Fact]
    public async Task CategoryChange_ReopensDismissedSuggestions_WithNewResults()
    {
        var categoryId = Guid.NewGuid();
        _categoryService
            .Setup(s => s.GetCategoriesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Success<List<CategoryListDto>>(new List<CategoryListDto>
            {
                new() { Id = categoryId, Name = "Lácteos" }
            }));
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        // Dismiss through an outside pointerdown.
        await PointerDownOutsideAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Empty(cut.FindAll("[data-testid^='product-result-']")));

        // The category option must have landed before driving the select.
        cut.WaitForAssertion(
            () => Assert.Contains(
                cut.FindAll("select option"),
                o => o.TextContent == "Lácteos"));

        // Category change → re-show (loading surface first), then the debounced
        // fetch for the new category delivers the results again.
        cut.Find("select").Change(categoryId.ToString());
        cut.WaitForAssertion(
            () => Assert.Equal("true", input.GetAttribute("aria-expanded")));

        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        // The fresh query carried the new category — exactly once (the dismissal
        // itself never fetched).
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), categoryId.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // Designer P2 fix: the transparent z-40 dismiss overlay swallowed the first
    // click on cart/header controls. It is gone — no overlay in any state, and the
    // search box carries no stacking raise (open, closed or dismissed), so it never
    // paints over the mobile drawer, its backdrop or toasts.
    [Fact]
    public async Task NoDismissOverlay_AndNoStackingRaise_InAnyState()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.DoesNotContain("z-50", cut.Find(".glass-search").GetAttribute("class") ?? "");

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid^='product-result-']")));

        Assert.Empty(cut.FindAll("[data-testid='pos-search-dismiss-overlay']"));
        Assert.Empty(cut.FindAll(".fixed.inset-0"));
        Assert.DoesNotContain("z-50", cut.Find(".glass-search").GetAttribute("class") ?? "");
    }

    // The outside-pointer listener follows the popup: registered on the root element
    // when it opens, unregistered when it closes, re-registered on re-show, and
    // released on dispose. A pointerdown callback while already closed is a no-op.
    [Fact]
    public async Task OutsidePointer_RegistersOnOpen_UnregistersOnClose_AndOnDispose()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        // Closed: nothing registered (the module is not even imported).
        Assert.Empty(_outsidePointer.Invocations["register"]);

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["register"]));
        Assert.IsType<ElementReference>(_outsidePointer.Invocations["register"][0].Arguments[0]);

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["unregister"]));

        // A late callback while closed changes nothing.
        await PointerDownOutsideAsync(cut);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));

        input.Focus();
        cut.WaitForAssertion(() => Assert.Equal(2, _outsidePointer.Invocations["register"].Count));

        await DisposeComponentsAsync();
        Assert.Equal(2, _outsidePointer.Invocations["unregister"].Count);
    }

    // Designer P2 fix (Ctrl+K with the mobile drawer open): PosLayout cascades the
    // drawer state; while it is open the popup never renders — not even when the
    // user types — and opening the drawer dismisses open suggestions (term kept),
    // so closing it does not pop them back until refocus or a keystroke.
    [Fact]
    public async Task DrawerOpen_SuppressesPopup_EvenWhileTyping_AndDismissesOpenSuggestions()
    {
        SetupSearchResults(MakeProduct());

        // Same cascade PosLayout provides around @Body. Every re-render passes all
        // three parameters (CascadingValue resets unspecified ones).
        void Params(ComponentParameterCollectionBuilder<CascadingValue<bool>> p, bool open) => p
            .Add(c => c.Name, "PosDrawerOpen")
            .Add(c => c.Value, open)
            .AddChildContent<ProductSearch>();

        var host = Render<CascadingValue<bool>>(p => Params(p, false));
        var input = host.Find("#pos-product-search");
        var cut = host.FindComponent<ProductSearch>();

        input.Input("test");
        await FireDebounceAsync(cut);
        host.WaitForAssertion(
            () => Assert.NotEmpty(host.FindAll("[data-testid^='product-result-']")));

        // Drawer opens: the open popup is dismissed, term kept, listener released.
        host.Render(p => Params(p, true));
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[role='listbox']")));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("test", input.GetAttribute("value"));
        host.WaitForAssertion(() => Assert.Single(_outsidePointer.Invocations["unregister"]));

        // Ctrl+K + typing while the drawer is open: still no popup.
        input.Focus();
        input.Input("test2");
        await FireDebounceAsync(cut);
        host.WaitForAssertion(() => Assert.Equal("test2", input.GetAttribute("value")));
        Assert.Empty(host.FindAll("[role='listbox']"));
        Assert.Empty(host.FindAll("[data-testid^='product-result-']"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));

        // Drawer closes: the typed term re-opens the popup (the keystroke above
        // already cleared the dismissal) with the fresh results.
        host.Render(p => Params(p, false));
        host.WaitForAssertion(
            () => Assert.NotEmpty(host.FindAll("[data-testid^='product-result-']")));
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
    }

    [Fact]
    public async Task SelectUnitProduct_InvokesOnProductSelect()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct(unitType: "Unit") }.AsReadOnly() };

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnProductSelect, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]").Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct));
    }

    [Fact]
    public async Task SelectWeightProduct_InvokesOnWeightRequired()
    {
        ProductDto? selectedProduct = null;
        var products = new PaginatedResponse<ProductDto> { Items = new List<ProductDto> { MakeProduct(unitType: "Weight") }.AsReadOnly() };

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(products, false, false, null, false));

        var cut = Render<ProductSearch>(p => p
            .Add(c => c.OnWeightRequired, EventCallback.Factory.Create<ProductDto>(this, (ProductDto p) => selectedProduct = p)));

        var input = cut.Find("#pos-product-search");
        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        cut.WaitForElement("button[data-testid^=\"product-result-\"]").Click();

        cut.WaitForAssertion(() => Assert.NotNull(selectedProduct));
    }

    // The maker sweep flagged the old shape as vacuous-pass (PR #641 finding,
    // task-harden-vacuous-pass-asserts-in-productsearchtest): its only assert was
    // DoesNotContain("Buscando"), but the initial markup lacks that copy before
    // the debounce even fires — the test passed even with the mock succeeding and
    // the error path never running (recorded on the item). A bare Exception (the
    // HttpRequestException channel has its own sibling above) must take the same
    // honest recoverable-error path — the fetch catch is total, not type-specific.
    // Posted-render observation per the file idiom: FireDebounceAsync delivery,
    // then the settled surface through the wait floor.
    [Fact]
    public async Task SearchError_HandlesGracefully()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("API error"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        // Positive observation of the settled failure surface — the error state
        // can only render after the fetch ran and failed, so this cannot pass
        // against a surface that never started loading. Only then pin the rest:
        // loading exited, the recoverable error offers Reintentar, and the
        // failure never reads as the successful-empty copy.
        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));

        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("Buscando", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }

    private void SetupSearchResults(params ProductDto[] items)
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<PaginatedResponse<ProductDto>>(
                new PaginatedResponse<ProductDto> { Items = items.ToList().AsReadOnly() },
                false, false, null, false));
    }

    // ARIA APG combobox semantics (task-pos-search-combobox-semantics): the search input
    // exposes the results dropdown as a combobox popup — expanded state, aria-controls
    // pointing at a role="listbox", options with stable ids, and aria-activedescendant
    // mirroring the arrow-key selection while DOM focus stays on the input. The keyboard
    // behavior itself stays pinned by the KeyboardNavigation_* and OutOfStockResult_* tests.

    [Fact]
    public void Combobox_Collapsed_InputExposesComboboxRoleWithoutPopup()
    {
        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("Buscar productos", input.GetAttribute("aria-label"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("listbox", input.GetAttribute("aria-haspopup"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
    }

    [Fact]
    public async Task Combobox_ExpandedWithResults_ExposesListboxAndOptions()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));

        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));

        var listbox = cut.Find("#pos-product-search-listbox");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        Assert.False(listbox.HasAttribute("hidden"));

        var options = cut.FindAll("[role='option']");
        Assert.Equal(2, options.Count);
        Assert.Equal($"pos-product-search-option-{apple.Id}", options[0].GetAttribute("id"));
        Assert.Equal($"pos-product-search-option-{banana.Id}", options[1].GetAttribute("id"));
        Assert.All(options, option => Assert.Equal("false", option.GetAttribute("aria-selected")));
        Assert.All(options, option => Assert.Equal("-1", option.GetAttribute("tabindex")));
    }

    [Fact]
    public async Task Combobox_Loading_ExpandedWithHiddenListbox()
    {
        var tcs = new TaskCompletionSource<QueryResult<PaginatedResponse<ProductDto>>>();
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(tcs.Task);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Buscando", cut.Markup));

        // While loading the popup is visible ("Buscando..."), so the combobox stays
        // expanded and the aria-controls target (an empty, hidden listbox) exists.
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        Assert.True(cut.Find("#pos-product-search-listbox").HasAttribute("hidden"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public async Task Combobox_ZeroResults_ExpandedWithHiddenEmptyListbox()
    {
        SetupSearchResults();

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("zzz-no-match");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("No se encontraron productos", cut.Markup));

        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("pos-product-search-listbox", input.GetAttribute("aria-controls"));
        var listbox = cut.Find("#pos-product-search-listbox");
        Assert.Equal("listbox", listbox.GetAttribute("role"));
        Assert.True(listbox.HasAttribute("hidden"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public async Task Combobox_ArrowDown_MovesActiveDescendantAndSelectedOption()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));

        // bug-productsearchtest-sync-asserts-still-race-posted-handlers: each
        // keydown handler's render is posted through the renderer's sync context —
        // under full-suite load it can land after the test's next statement, so
        // observe every keystroke's combobox state through the wait floor (same
        // idiom as the Combobox_Escape sibling).
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.Equal($"pos-product-search-option-{apple.Id}", input.GetAttribute("aria-activedescendant"));
                Assert.Equal("true", cut.Find($"#pos-product-search-option-{apple.Id}").GetAttribute("aria-selected"));
                Assert.Equal("false", cut.Find($"#pos-product-search-option-{banana.Id}").GetAttribute("aria-selected"));
            });

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.Equal($"pos-product-search-option-{banana.Id}", input.GetAttribute("aria-activedescendant"));
                Assert.Equal("false", cut.Find($"#pos-product-search-option-{apple.Id}").GetAttribute("aria-selected"));
                Assert.Equal("true", cut.Find($"#pos-product-search-option-{banana.Id}").GetAttribute("aria-selected"));
            });
    }

    [Fact]
    public async Task Combobox_ArrowDownClampsAtLastOption_AndArrowUpPastFirstClearsActiveDescendant()
    {
        var apple = MakeProduct(name: "Apple");
        var banana = MakeProduct(name: "Banana");
        SetupSearchResults(apple, banana);

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("fruit");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Apple", cut.Markup));

        // Existing clamping behavior: ArrowDown past the last option stays on it.
        // bug-productsearchtest-sync-asserts-still-race-posted-handlers: the keydown
        // handlers run in posted order on the renderer's sync context, but their
        // renders land asynchronously — under load the last posted render can land
        // after the test's next statement, so observe each settled state through
        // the wait floor instead of racing it (same idiom as the Escape sibling).
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        cut.WaitForAssertion(
            () => Assert.Equal($"pos-product-search-option-{banana.Id}", input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        cut.WaitForAssertion(
            () => Assert.Equal($"pos-product-search-option-{apple.Id}", input.GetAttribute("aria-activedescendant")));

        // Back above the first option: no active option, nothing announced as selected.
        input.KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        cut.WaitForAssertion(
            () =>
            {
                Assert.False(input.HasAttribute("aria-activedescendant"));
                Assert.All(cut.FindAll("[role='option']"), option => Assert.Equal("false", option.GetAttribute("aria-selected")));
            });
    }

    [Fact]
    public async Task Combobox_Escape_CollapsesPopupAndClearsActiveDescendant()
    {
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        input.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // bug-productsearch-escape-test-flakes-under-full-suite-load: the ArrowDown
        // handler's render is posted through the renderer's sync context too — the
        // active descendant must be observable before Escape is pressed at all.
        cut.WaitForAssertion(
            () => Assert.NotNull(input.GetAttribute("aria-activedescendant")));

        input.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        // Same posted-handler delivery for the Escape collapse render: observe it
        // through the wait floor, then assert the collapsed combobox structure.
        cut.WaitForAssertion(
            () => Assert.Equal("false", input.GetAttribute("aria-expanded")));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.Empty(cut.FindAll("[role='listbox']"));
        Assert.Empty(cut.FindAll("[role='option']"));
    }

    [Fact]
    public void CategoryFilter_SelectHasAccessibleName()
    {
        // bug-missing-accessible-names-and-labels: the category <select> renders without a
        // visible caption, so its accessible name is the aria-label (sibling convention of
        // the search input, whose name is also an aria-label).
        var cut = Render<ProductSearch>();
        var select = cut.Find("select");

        Assert.Equal("Filtrar por categoría", select.GetAttribute("aria-label"));
    }

    // ---- Search failure states (bug-misleading-failure-states) --------------
    // A failed search (QueryResult.IsError or a thrown fetch) must never read as
    // "No se encontraron productos" — that copy is reserved for a successful
    // query with no matches — and the previous search's rows must never linger
    // behind a failed new query. Both channels render the honest recoverable
    // error with "Reintentar" re-running the live term's fetch.

    [Fact]
    public async Task QueryResultFailure_ShowsErrorStateWithRetry_NotEmptyCopy_AndRetryRefetches()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(QueryResultFixtures.Failure<PaginatedResponse<ProductDto>>("boom"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));

        _productService.Invocations.Clear();
        SetupSearchResults(MakeProduct());

        cut.Find("[data-testid='pos-search-retry']").Click();

        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='pos-search-load-error']"));
        // Exactly the explicit retry through the load path.
        _productService.Verify(
            s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ThrownFetch_ShowsErrorStateWithRetry_NotEmptyCopy()
    {
        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.Contains("Reintentar", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }

    [Fact]
    public async Task FailedSearch_AfterSuccessfulOne_ClearsStaleRows_AndShowsError()
    {
        // First search succeeds; a second, different term fails. The old rows
        // must not stay on screen as if they matched the failed term.
        SetupSearchResults(MakeProduct());

        var cut = Render<ProductSearch>();
        var input = cut.Find("#pos-product-search");

        input.Input("test");
        await FireDebounceAsync(cut);
        cut.WaitForAssertion(
            () => Assert.Contains("Test Product", cut.Markup));

        _productService
            .Setup(s => s.GetProductsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("network down"));

        input.Input("different");
        await FireDebounceAsync(cut);

        cut.WaitForAssertion(
            () => Assert.NotEmpty(cut.FindAll("[data-testid='pos-search-load-error']")));
        Assert.Empty(cut.FindAll("[data-testid^='product-result-']"));
        Assert.DoesNotContain("Test Product", cut.Markup);
        Assert.DoesNotContain("No se encontraron productos", cut.Markup);
    }
}
