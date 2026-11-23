
namespace ArggonStores.Web.Services.Abstractions;






public interface IStorefrontService
{

    Task<QueryResult<PaginatedResponse<StorefrontProductDto>>> GetStorefrontProductsAsync(
        string? subdomain = null, string? search = null, int page = 1, int pageSize = 24,
        Guid? categoryId = null, CancellationToken ct = default);

    Task<QueryResult<List<StorefrontCategoryDto>>> GetStorefrontCategoriesAsync(string? subdomain = null, CancellationToken ct = default);

    Task<QueryResult<StorefrontProductDto>> GetStorefrontProductAsync(Guid id, string? subdomain = null, CancellationToken ct = default);

    Task<QueryResult<PublicCartDto>> GetCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default);

    Task<PublicCartDto> CreateOrUpdateCartAsync(CreateOrUpdateCartRequest request, string? subdomain = null, CancellationToken ct = default);




    Task<PublicCartDto> CreateOrUpdateCartAsCustomerAsync(CreateOrUpdateCartRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default);

    Task DeleteCartAsync(Guid cartId, string? subdomain = null, CancellationToken ct = default);

    Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, string? subdomain = null, CancellationToken ct = default);






    Task<EcommerceOrderDto> CreateOrderAsCustomerAsync(CreateOrderRequest request, string accessToken, string? subdomain = null, CancellationToken ct = default);

    Task<QueryResult<EcommerceOrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default);

    Task<QueryResult<EcommerceOrderDto?>> GetOrderStatusAsync(string token, CancellationToken ct = default);


    Task<PaymentPreferenceResponse> CreatePaymentPreferenceAsync(Guid orderId, string? token, CancellationToken ct = default);
}
