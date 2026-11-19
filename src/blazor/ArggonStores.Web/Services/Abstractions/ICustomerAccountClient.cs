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

    /// <summary>
    /// Registers a customer account (POST /api/account/register). On success the API has
    /// already set the refresh session cookie and the response carries the access token
    /// and profile, which the caller must adopt via
    /// <see cref="ICustomerSessionState.ApplySignIn"/>. Fails with the server's
    /// validation message (duplicate email, weak password, ...).
    /// </summary>
    Task<CustomerAuthResponse> RegisterAsync(CustomerRegisterRequest request, CancellationToken ct = default);

    /// <summary>Loads one page of the customer's cross-store order history.</summary>
    Task<PaginatedResponse<CustomerOrderDto>> GetOrdersAsync(int page, int pageSize = 10, CancellationToken ct = default);

    /// <summary>
    /// Loads the full detail of one of the customer's own orders
    /// (spec-customer-order-detail-pay-145). A 404 surfaces as
    /// <see cref="CustomerApiException"/> with <see cref="CustomerApiException.StatusCode"/> 404 —
    /// foreign and unknown ids are indistinguishable.
    /// </summary>
    Task<CustomerOrderDetailDto> GetOrderDetailAsync(Guid orderId, CancellationToken ct = default);

    /// <summary>
    /// Starts the pay-now flow for one of the customer's own pending orders: returns
    /// the MercadoPago init_point. The caller must pass it through
    /// <see cref="Helpers.PaymentRedirectValidator.IsAllowedInitPoint"/> before navigating.
    /// </summary>
    Task<PaymentPreferenceResponse> CreateOrderPaymentPreferenceAsync(Guid orderId, CancellationToken ct = default);

    /// <summary>
    /// Right of access (#742): downloads the JSON export of the shopper's account,
    /// addresses and order history (GET /api/account/me/export).
    /// </summary>
    Task<byte[]> ExportMyDataAsync(CancellationToken ct = default);

    /// <summary>
    /// Right of suppression (#742): anonymizes the account after password + email
    /// confirmation (DELETE /api/account/me). The caller signs the session out on success.
    /// </summary>
    Task DeleteMyAccountAsync(CustomerDeleteAccountRequest request, CancellationToken ct = default);
}
