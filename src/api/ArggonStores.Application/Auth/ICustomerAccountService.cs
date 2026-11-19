using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ErrorOr;

namespace ArggonStores.Application.Auth;

public interface ICustomerAccountService
{
    /// <summary>
    /// Registers a customer: validates input, enforces case-insensitive email uniqueness,
    /// stores a password hash, and issues an authenticated session. Guest-order auto-claim
    /// at register is disabled (#1045); verified-email linking is owned separately.
    /// </summary>
    Task<ErrorOr<CustomerAuthResult>> RegisterAsync(CustomerRegisterRequest request, string? deviceFingerprint = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Authenticates a customer with lockout handling. Failure returns a single generic
    /// error that never reveals whether the email or the password was wrong; locked
    /// accounts are rejected even with valid credentials.
    /// </summary>
    Task<ErrorOr<CustomerAuthResult>> LoginAsync(CustomerLoginRequest request, string? deviceFingerprint = null, CancellationToken cancellationToken = default);

    /// <summary>Revokes the whole refresh-token family the given token belongs to.</summary>
    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerDto>> GetProfileAsync(Guid customerId, CancellationToken cancellationToken = default);

    Task<ErrorOr<CustomerDto>> UpdateProfileAsync(Guid customerId, CustomerProfileUpdateRequest request, CancellationToken cancellationToken = default);

    // NOTE: the self-service password reset methods (RequestPasswordResetAsync /
    // ConfirmPasswordResetAsync) were RETIRED with their endpoints: reset tokens were
    // generated and persisted but never delivered (no email/notification layer).
    // task-password-reset-tokens-are-never-delivered-no-email-layer records the
    // decision; the token persistence infra on the Customer aggregate stays for
    // historical data and future reuse.

    /// <summary>
    /// Changes the password for an authenticated customer: verifies the current password,
    /// validates the new one and signs out the other sessions (every refresh family
    /// except the one that performed the change).
    /// </summary>
    Task<ErrorOr<Success>> ChangePasswordAsync(Guid customerId, CustomerChangePasswordRequest request, string? currentRefreshToken, CancellationToken cancellationToken = default);

    /// <summary>Lists the customer's saved addresses, default first.</summary>
    Task<ErrorOr<IReadOnlyList<CustomerAddressDto>>> GetAddressesAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a saved address. The first saved address always becomes the default;
    /// an explicit default clears the previous one (one-default invariant).
    /// </summary>
    Task<ErrorOr<CustomerAddressDto>> CreateAddressAsync(Guid customerId, CustomerAddressRequest request, CancellationToken cancellationToken = default);

    /// <summary>Updates a saved address owned by the customer.</summary>
    Task<ErrorOr<CustomerAddressDto>> UpdateAddressAsync(Guid customerId, Guid addressId, CustomerAddressRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes a saved address owned by the customer.</summary>
    Task<ErrorOr<Success>> DeleteAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default);

    /// <summary>Designates a saved address as the customer's (single) default.</summary>
    Task<ErrorOr<CustomerAddressDto>> SetDefaultAddressAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of the customer's orders across all vendor stores (server-enforced
    /// from the session identity), each row carrying the store identity and including
    /// guest orders claimed at registration.
    /// </summary>
    Task<ErrorOr<PaginatedResponse<CustomerOrderDto>>> GetOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the full detail of one of the customer's own orders (items, totals,
    /// fulfillment, payment state). Any id that is not one of the customer's orders
    /// is a NotFound — foreign and unknown ids are indistinguishable.
    /// </summary>
    Task<ErrorOr<CustomerOrderDetailDto>> GetOrderDetailAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the MercadoPago payment preference for one of the customer's own
    /// orders (order detail pay-now, spec-customer-order-detail-pay-145). Only orders
    /// still PendingPayment are payable: cash and already-paid orders are refused by
    /// the payment service, and cancelled/fulfilled orders here; the caller proves
    /// ownership through the session customer id. PublicKey is left empty — the
    /// redirect flow consumes only InitPoint.
    /// </summary>
    Task<ErrorOr<PaymentPreferenceResponse>> CreateOrderPaymentPreferenceAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Full machine-readable export of the shopper's personal data (Ley 25.326 arts. 14-15,
    /// #742): account, saved addresses and cross-store order history with items. Never
    /// includes password hashes or refresh tokens.
    /// </summary>
    Task<ErrorOr<CustomerDataExportDto>> ExportDataAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Self-service account deletion (Ley 25.326 art. 16, #742): re-verifies the current
    /// password, requires the account email as confirmation, refuses while an order is in
    /// progress, anonymizes the account + saved addresses + carts + order buyer identity
    /// (financial data stays for legal retention) and revokes every refresh token.
    /// </summary>
    Task<ErrorOr<Success>> DeleteAccountAsync(Guid customerId, CustomerDeleteAccountRequest request, CancellationToken cancellationToken = default);
}
