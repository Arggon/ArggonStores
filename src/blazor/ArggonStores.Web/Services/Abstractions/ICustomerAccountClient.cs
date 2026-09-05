using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Customer account client for the accounts-host pages (openspec
/// add-customer-checkout-profile, group 3): profile updates, password change, sign-in
/// and the cross-store order history. Calls carry browser credentials (session +
/// antiforgery cookies), the customer bearer token and the antiforgery header on
/// mutations.
/// </summary>
public interface ICustomerAccountClient
{
    /// <summary>Updates name/phone on the customer profile (PUT /api/account/profile).</summary>
    Task<CustomerDto> UpdateProfileAsync(CustomerProfileUpdateRequest request, CancellationToken ct = default);

    /// <summary>
    /// Changes the password (POST /api/account/change-password). Fails with the server
    /// error message when the current password is wrong or the new one is weak.
    /// </summary>
    Task ChangePasswordAsync(CustomerChangePasswordRequest request, CancellationToken ct = default);

    /// <summary>
    /// Signs a customer in (POST /api/account/login). The returned tokens/profile must be
    /// adopted via <see cref="ICustomerSessionState.ApplySignIn"/> by the caller.
    /// </summary>
    Task<CustomerAuthResponse> LoginAsync(CustomerLoginRequest request, CancellationToken ct = default);

    /// <summary>Loads one page of the customer's cross-store order history.</summary>
    Task<PaginatedResponse<CustomerOrderDto>> GetOrdersAsync(int page, int pageSize = 10, CancellationToken ct = default);
}
