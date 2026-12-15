using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ErrorOr;

namespace ArggonStores.Application.Auth;

public interface ICustomerAccountService
{
    Task<ErrorOr<CustomerAuthResult>> RegisterAsync(CustomerRegisterRequest request, string? deviceFingerprint = null, string? ipAddress = null, string? userAgent = null, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerAuthResult>> LoginAsync(CustomerLoginRequest request, string? deviceFingerprint = null, CancellationToken cancellationToken = default);

    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerDto>> GetProfileAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerDto>> UpdateProfileAsync(Guid customerId, CustomerProfileUpdateRequest request, CancellationToken cancellationToken = default);


    Task<ErrorOr<Success>> ChangePasswordAsync(Guid customerId, CustomerChangePasswordRequest request, string? currentRefreshToken, CancellationToken cancellationToken = default);

    Task<ErrorOr<IReadOnlyList<CustomerAddressDto>>> GetAddressesAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerAddressDto>> CreateAddressAsync(Guid customerId, CustomerAddressRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerAddressDto>> UpdateAddressAsync(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<Success>> DeleteAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerAddressDto>> SetDefaultAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default);

    Task<ErrorOr<PaginatedResponse<CustomerOrderDto>>> GetOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerOrderDetailDto>> GetOrderDetailAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);

    Task<ErrorOr<PaymentPreferenceResponse>> CreateOrderPaymentPreferenceAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerDataExportDto>> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<ErrorOr<Success>> DeleteAccountAsync(Guid customerId, CustomerDeleteAccountRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<GuestOrderDataExportDto>> ExportGuestOrderDataAsync(GuestOrderDataRequest request, CancellationToken cancellationToken = default);

    Task<ErrorOr<Success>> AnonymizeGuestOrderAsync(GuestOrderDataRequest request, CancellationToken cancellationToken = default);
}
