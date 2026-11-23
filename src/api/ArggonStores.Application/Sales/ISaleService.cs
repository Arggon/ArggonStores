using ArggonStores.Application.Sales;
using ArggonStores.Shared.Products;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Sales;

public interface ISaleService
{
    Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId, CancellationToken cancellationToken = default);





    Task<StoreCustomer?> ResolveCustomerAsync(Guid storeId, Guid? customerId, CancellationToken cancellationToken = default)
        => customerId is null || customerId == Guid.Empty
            ? Task.FromResult<StoreCustomer?>(null)
            : throw new NotSupportedException("Customer resolution is not supported by this sale service.");
    Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId, CancellationToken cancellationToken = default);
    Task<PaginatedResponse<SaleResponse>> GetSalesAsync(string? search, int page, int pageSize, DateTime? fromDate, DateTime? toDate, Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default);
    Task<SaleResponse?> GetSaleByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default);





    Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId, bool stockMovementAlreadyRecorded, CancellationToken cancellationToken = default);
}
