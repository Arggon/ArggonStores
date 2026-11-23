using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;








public interface ICustomerAccountClient
{

    Task<CustomerDto> UpdateProfileAsync(CustomerProfileUpdateRequest request, CancellationToken ct = default);





    Task ChangePasswordAsync(CustomerChangePasswordRequest request, CancellationToken ct = default);





    Task<CustomerAuthResponse> LoginAsync(CustomerLoginRequest request, CancellationToken ct = default);








    Task<CustomerAuthResponse> RegisterAsync(CustomerRegisterRequest request, CancellationToken ct = default);


    Task<PaginatedResponse<CustomerOrderDto>> GetOrdersAsync(int page, int pageSize = 10, CancellationToken ct = default);







    Task<CustomerOrderDetailDto> GetOrderDetailAsync(Guid orderId, CancellationToken ct = default);






    Task<PaymentPreferenceResponse> CreateOrderPaymentPreferenceAsync(Guid orderId, CancellationToken ct = default);





    Task<byte[]> ExportMyDataAsync(CancellationToken ct = default);





    Task DeleteMyAccountAsync(CustomerDeleteAccountRequest request, CancellationToken ct = default);
}
