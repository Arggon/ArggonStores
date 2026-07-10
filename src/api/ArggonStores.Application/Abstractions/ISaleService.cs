using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Abstractions;

public interface ISaleService
{
    Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId);
    Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId);
    Task<PaginatedResponse<SaleResponse>> GetSalesAsync(string? search, int page, int pageSize, DateTime? fromDate, DateTime? toDate, Guid? storeId = null);
    Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null);
    Task<SaleResponse?> GetSaleByIdAsync(Guid id);
    Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId);
    Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId);
}
