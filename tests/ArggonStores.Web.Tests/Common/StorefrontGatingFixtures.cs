namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Selects which <c>GetStorefrontProductsAsync</c> request a storefront catalog
/// setup answers (task-issue-11). <see cref="Any"/> answers every request; the
/// per-axis factories (<see cref="ForSearch"/>, <see cref="OnPage"/>,
/// <see cref="InCategory"/>) match their axis's EXACT value — so a null-category
/// or empty-search setup stays a narrow matcher and never widens into "any".
/// Narrowness is load-bearing: Moq resolves overlapping setups
/// last-registered-wins, and the stale-response tests rely on exact matchers to
/// keep per-filter (and gated) responses apart.
/// </summary>
public sealed class StorefrontProductRequest
{
    internal enum MatchAxis { Any, Search, Page, Category }

    private StorefrontProductRequest(MatchAxis axis, string? searchTerm = null, int? page = null, Guid? categoryId = null)
    {
        Axis = axis;
        SearchTerm = searchTerm;
        Page = page;
        CategoryId = categoryId;
    }

    /// <summary>Answers every GetStorefrontProductsAsync request.</summary>
    public static StorefrontProductRequest Any { get; } = new(MatchAxis.Any);

    /// <summary>Answers only requests carrying exactly <paramref name="searchTerm"/> (string.Empty matches the unfiltered load).</summary>
    public static StorefrontProductRequest ForSearch(string searchTerm) => new(MatchAxis.Search, searchTerm: searchTerm);

    /// <summary>Answers only requests for exactly <paramref name="page"/> (1-based).</summary>
    public static StorefrontProductRequest OnPage(int page) => new(MatchAxis.Page, page: page);

    /// <summary>Answers only requests for exactly <paramref name="categoryId"/> — pass null for the unfiltered catalog.</summary>
    public static StorefrontProductRequest InCategory(Guid? categoryId) => new(MatchAxis.Category, categoryId: categoryId);

    internal MatchAxis Axis { get; }
    internal string? SearchTerm { get; }
    internal int? Page { get; }
    internal Guid? CategoryId { get; }
}

/// <summary>
/// Single home for the storefront catalog gating fixtures (task-issue-11,
/// consolidating the helpers that review of PR #416 found duplicated between
/// StorefrontPageTest and StorefrontPaginationTest):
/// <list type="bullet">
/// <item><c>MakeProductPage</c> — builder for the
/// <c>QueryResult&lt;PaginatedResponse&lt;StorefrontProductDto&gt;&gt;</c> the product
/// loads consume.</item>
/// <item><c>SetupProducts</c> / <c>SetupDelayedProducts</c> — immediate and
/// gate-deferred (TaskCompletionSource, no timing races) mock setups,
/// parametrized by <see cref="StorefrontProductRequest"/> instead of one copied
/// helper combination per category/search/page axis.</item>
/// <item><c>WaitForQuiescence</c> — named idiom for the renderer-drain
/// <c>cut.WaitForAssertion(() =&gt; cut.Render())</c>.</item>
/// </list>
/// Stateless like <see cref="StorefrontTestFixtures"/>; safe under xUnit parallel
/// execution.
/// </summary>
public static class StorefrontGatingFixtures
{
    /// <summary>Page size the storefront product grid always requests.</summary>
    private const int PageSize = 24;

    /// <summary>
    /// Builds a successful product page whose <c>TotalCount</c> is exactly
    /// <paramref name="items"/>.Length — the single-page catalog shape most
    /// tests want (counters read "… (N)" straight from the stubbed items).
    /// </summary>
    public static QueryResult<PaginatedResponse<StorefrontProductDto>> MakeProductPage(params StorefrontProductDto[] items) =>
        MakePage(null, items);

    /// <summary>
    /// Same page shape for a multi-page catalog: <c>TotalCount</c> becomes
    /// <paramref name="totalPages"/> × 24, so pagination counters ("Mostrando
    /// página 2 de 10") and pager bounds render from a catalog larger than the
    /// single page actually stubbed.
    /// </summary>
    public static QueryResult<PaginatedResponse<StorefrontProductDto>> MakeProductPage(int totalPages, params StorefrontProductDto[] items) =>
        MakePage(totalPages, items);

    private static QueryResult<PaginatedResponse<StorefrontProductDto>> MakePage(int? totalPages, StorefrontProductDto[] items) =>
        QueryResultFixtures.Success(new PaginatedResponse<StorefrontProductDto>
        {
            Items = items.ToList().AsReadOnly(),
            PageSize = PageSize,
            TotalCount = totalPages is { } pages ? pages * PageSize : items.Length,
        });

    // ---- Immediate setups (response returns as soon as the page requests it) ----

    /// <summary>
    /// Registers an immediate <c>GetStorefrontProductsAsync</c> answer for EVERY
    /// request: the mock resolves to a page built by
    /// <see cref="MakeProductPage(StorefrontProductDto[])"/> (TotalCount = items.Length).
    /// </summary>
    public static void SetupProducts(this Mock<IStorefrontService> storefront, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, StorefrontProductRequest.Any, MakePage(null, items), gate: null, throwOnRelease: null);

    /// <summary>
    /// Immediate answer for every request, sized as a multi-page catalog
    /// (TotalCount = <paramref name="totalPages"/> × 24) so pagination counters
    /// ("Mostrando página 2 de 10") and pager bounds render from it.
    /// </summary>
    public static void SetupProducts(this Mock<IStorefrontService> storefront, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, StorefrontProductRequest.Any, MakePage(totalPages, items), gate: null, throwOnRelease: null);

    /// <summary>
    /// Immediate answer only for requests matching <paramref name="request"/>
    /// (search term / page / category, exact — see <see cref="StorefrontProductRequest"/>),
    /// with TotalCount = items.Length.
    /// </summary>
    public static void SetupProducts(this Mock<IStorefrontService> storefront, StorefrontProductRequest request, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(null, items), gate: null, throwOnRelease: null);

    /// <summary>Matched immediate answer for a multi-page catalog (TotalCount = totalPages × 24).</summary>
    public static void SetupProducts(this Mock<IStorefrontService> storefront, StorefrontProductRequest request, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate: null, throwOnRelease: null);

    // ---- Gated setups (response parks on a TaskCompletionSource until released) ----

    /// <summary>
    /// Registers a gate-deferred <c>GetStorefrontProductsAsync</c> answer for
    /// requests matching <paramref name="request"/>: they park on
    /// <paramref name="gate"/> until it is released (<c>SetResult</c>), then return
    /// the page. Holding a superseded response in flight this way is what makes
    /// the stale-response tests deterministic: no timing races.
    /// </summary>
    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(null, items), gate, throwOnRelease: null);

    /// <summary>Matched gated answer for a multi-page catalog (TotalCount = totalPages × 24).</summary>
    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate, throwOnRelease: null);

    /// <summary>
    /// Matched gated answer that THROWS after the gate is released
    /// (<paramref name="throwOnRelease"/>) — the cancellation-semantics shape: a
    /// superseded request observes cancellation when the newer load starts, and
    /// the test proves the error never surfaces.
    /// </summary>
    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, Func<Exception> throwOnRelease, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate, throwOnRelease);

    private static void SetupProductsCore(
        Mock<IStorefrontService> storefront,
        StorefrontProductRequest request,
        QueryResult<PaginatedResponse<StorefrontProductDto>> page,
        TaskCompletionSource? gate,
        Func<Exception>? throwOnRelease)
    {
        // One branch per axis: the It.* matchers must appear directly inside the
        // Setup expression, so the axis discriminator (not runtime matcher
        // construction) picks the exact-match position. Each matcher mirrors the
        // shape the consolidated helpers used before: exact value for the active
        // axis (including null/empty), It.IsAny everywhere else.
        var setup = request.Axis switch
        {
            StorefrontProductRequest.MatchAxis.Search => storefront.Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(),
                It.Is<string?>(t => t == request.SearchTerm),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())),
            StorefrontProductRequest.MatchAxis.Page => storefront.Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(),
                It.Is<int>(p => p == request.Page),
                It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())),
            StorefrontProductRequest.MatchAxis.Category => storefront.Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(),
                It.Is<Guid?>(c => c == request.CategoryId),
                It.IsAny<CancellationToken>())),
            _ => storefront.Setup(s => s.GetStorefrontProductsAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())),
        };

        if (gate is null)
        {
            setup.ReturnsAsync(page);
        }
        else
        {
            setup.Returns(new Func<Task<QueryResult<PaginatedResponse<StorefrontProductDto>>>>(
                async () =>
                {
                    await gate.Task;
                    if (throwOnRelease?.Invoke() is { } ex)
                    {
                        throw ex;
                    }

                    return page;
                }));
        }
    }

    /// <summary>
    /// Named idiom for <c>cut.WaitForAssertion(() =&gt; cut.Render())</c> — drains the
    /// test renderer's queued work after a gated response is released, BEFORE
    /// asserting on the resulting markup.
    ///
    /// Why this is load-bearing: releasing a TaskCompletionSource gate resumes the
    /// delayed mock's continuation on a worker thread, which enqueues render work
    /// on the renderer's FIFO queue. A bare assert right after <c>SetResult()</c>
    /// can run before that queued work is processed and would decide pass/fail
    /// against markup that does not yet reflect the late (stale) response —
    /// exactly the nondeterminism these tests exist to rule out. The trivially
    /// true WaitForAssertion body forces a render, which processes the queue; when
    /// the stale response is correctly discarded nothing visibly changes, which is
    /// why the idiom reads like a no-op. It is not one: it is what makes the
    /// following asserts deterministic (task-issue-11).
    /// </summary>
    public static void WaitForQuiescence<T>(this IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.WaitForAssertion(() => cut.Render());
}
