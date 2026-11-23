
namespace ArggonStores.Web.Services.Abstractions;





public interface ISaleService
{

    Task<QueryResult<CreateSaleResponse>> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default);

    Task<QueryResult<PaginatedResponse<SaleResponse>>> GetSalesAsync(
        int page = 1, int pageSize = 20, string? search = null,
        DateTime? fromDate = null, DateTime? toDate = null, CancellationToken ct = default);

    Task<QueryResult<SalesStatsResponse>> GetSalesStatsAsync(CancellationToken ct = default);

    Task<QueryResult<SaleResponse>> GetSaleAsync(Guid id, CancellationToken ct = default);

    Task<QueryResult<SaleResponse>> GetSaleByExternalIdAsync(string externalId, CancellationToken ct = default);

    Task<QueryResult<CardPaymentResponse>> ProcessCardPaymentAsync(CardPaymentRequest request, CancellationToken ct = default);

    Task VoidSaleAsync(Guid id, CancellationToken ct = default);
}
