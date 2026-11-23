namespace ArggonStores.Web.Tests.Common;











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


    public static StorefrontProductRequest Any { get; } = new(MatchAxis.Any);


    public static StorefrontProductRequest ForSearch(string searchTerm) => new(MatchAxis.Search, searchTerm: searchTerm);


    public static StorefrontProductRequest OnPage(int page) => new(MatchAxis.Page, page: page);


    public static StorefrontProductRequest InCategory(Guid? categoryId) => new(MatchAxis.Category, categoryId: categoryId);

    internal MatchAxis Axis { get; }
    internal string? SearchTerm { get; }
    internal int? Page { get; }
    internal Guid? CategoryId { get; }
}



















public static class StorefrontGatingFixtures
{

    private const int PageSize = 24;






    public static QueryResult<PaginatedResponse<StorefrontProductDto>> MakeProductPage(params StorefrontProductDto[] items) =>
        MakePage(null, items);







    public static QueryResult<PaginatedResponse<StorefrontProductDto>> MakeProductPage(int totalPages, params StorefrontProductDto[] items) =>
        MakePage(totalPages, items);

    private static QueryResult<PaginatedResponse<StorefrontProductDto>> MakePage(int? totalPages, StorefrontProductDto[] items) =>
        QueryResultFixtures.Success(new PaginatedResponse<StorefrontProductDto>
        {
            Items = items.ToList().AsReadOnly(),
            PageSize = PageSize,
            TotalCount = totalPages is { } pages ? pages * PageSize : items.Length,
        });








    public static void SetupProducts(this Mock<IStorefrontService> storefront, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, StorefrontProductRequest.Any, MakePage(null, items), gate: null, throwOnRelease: null);






    public static void SetupProducts(this Mock<IStorefrontService> storefront, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, StorefrontProductRequest.Any, MakePage(totalPages, items), gate: null, throwOnRelease: null);






    public static void SetupProducts(this Mock<IStorefrontService> storefront, StorefrontProductRequest request, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(null, items), gate: null, throwOnRelease: null);


    public static void SetupProducts(this Mock<IStorefrontService> storefront, StorefrontProductRequest request, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate: null, throwOnRelease: null);










    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(null, items), gate, throwOnRelease: null);


    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate, throwOnRelease: null);







    public static void SetupDelayedProducts(this Mock<IStorefrontService> storefront, TaskCompletionSource gate, StorefrontProductRequest request, Func<Exception> throwOnRelease, int totalPages, params StorefrontProductDto[] items) =>
        SetupProductsCore(storefront, request, MakePage(totalPages, items), gate, throwOnRelease);

    private static void SetupProductsCore(
        Mock<IStorefrontService> storefront,
        StorefrontProductRequest request,
        QueryResult<PaginatedResponse<StorefrontProductDto>> page,
        TaskCompletionSource? gate,
        Func<Exception>? throwOnRelease)
    {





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

















    public static void WaitForQuiescence<T>(this IRenderedComponent<T> cut)
        where T : IComponent =>
        cut.WaitForAssertion(() => cut.Render());
}
