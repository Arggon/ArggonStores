using ArggonStores.Shared;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for POS sale operations including sale creation, listing, payment processing, and voids.
/// All query methods use the stale-while-revalidate caching pattern.
/// </summary>
public interface ISaleService
{
    /// <summary>Creates a new sale from the current cart contents.</summary>
    Task<QueryResult<CreateSaleResponse>> CreateSaleAsync(CreateSaleRequest request);
    /// <summary>Gets a paginated list of sales, optionally filtered by search term and date range.</summary>
    Task<QueryResult<PaginatedResponse<SaleResponse>>> GetSalesAsync(
        int page = 1, int pageSize = 20, string? search = null,
        DateTime? fromDate = null, DateTime? toDate = null);
    /// <summary>Gets sales statistics (totals, counts, averages) for the current store.</summary>
    Task<QueryResult<SalesStatsResponse>> GetSalesStatsAsync();
    /// <summary>Gets a single sale by its ID.</summary>
    Task<QueryResult<SaleResponse>> GetSaleAsync(Guid id);
    /// <summary>Looks up a sale by its external payment processor ID.</summary>
    Task<QueryResult<SaleResponse>> GetSaleByExternalIdAsync(string externalId);
    /// <summary>Processes a card payment for a sale via the payment gateway.</summary>
    Task<QueryResult<CardPaymentResponse>> ProcessCardPaymentAsync(CardPaymentRequest request);
    /// <summary>Voids/cancels a sale by its ID.</summary>
    Task VoidSaleAsync(Guid id);
}
