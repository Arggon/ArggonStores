using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ErrorOr;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Shared, thread-safe call counter that the counting service decorators bump,
/// letting cache tests observe whether a request re-executed the underlying
/// service queries. One instance per test; decorators are scoped (one per
/// request) but share it.
/// </summary>
public sealed class QueryCounter
{
    public int Calls;
    public void Increment() => Interlocked.Increment(ref Calls);
}

/// <summary>
/// Pass-through <see cref="IStoreService"/> decorator that counts every call,
/// so tests can assert a cache hit served a request without re-querying.
/// </summary>
public sealed class CountingStoreService(IStoreService inner, QueryCounter counter) : IStoreService
{
    public Task<StoreSummaryDto?> GetSummaryByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetSummaryByIdAsync(id, cancellationToken);
    }

    public Task<List<StoreSummaryDto>> GetActiveStoresAsync(CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetActiveStoresAsync(cancellationToken);
    }

    public Task<StoreDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetByIdAsync(id, cancellationToken);
    }

    public Task<StoreDto?> GetBySubdomainAsync(string subdomain, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetBySubdomainAsync(subdomain, cancellationToken);
    }

    public Task<ErrorOr<StoreDto>> CreateAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.CreateAsync(request, cancellationToken);
    }

    public Task<ErrorOr<RegisterStoreResponseDto>> RegisterAsync(CreateStoreDto request, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.RegisterAsync(request, cancellationToken);
    }

    public Task<ErrorOr<StoreDto>> UpdateAsync(Guid id, UpdateStoreDto request, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.UpdateAsync(id, request, cancellationToken);
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.DeleteAsync(id, cancellationToken);
    }
}

/// <summary>
/// Pass-through <see cref="IStorefrontProductService"/> decorator that counts
/// every call (catalog cache-hit assertions).
/// </summary>
public sealed class CountingStorefrontProductService(IStorefrontProductService inner, QueryCounter counter) : IStorefrontProductService
{
    public Task<PaginatedResponse<StorefrontProductDto>> GetProductsAsync(
        string? search, int page, int pageSize, Guid? categoryId, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetProductsAsync(search, page, pageSize, categoryId, storeId, cancellationToken);
    }

    public Task<StorefrontProductDto?> GetProductByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetProductByIdAsync(id, storeId, cancellationToken);
    }

    public Task<List<StorefrontCategoryDto>> GetCategoriesAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        counter.Increment();
        return inner.GetCategoriesAsync(storeId, cancellationToken);
    }
}
