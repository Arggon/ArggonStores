using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Products;
using ErrorOr;

namespace ArggonStores.Application.Auth;

public interface ICustomerAccountService
{
    /// <summary>
    /// Registers a customer: validates input, enforces case-insensitive email uniqueness,
    /// stores a password hash, claims the most recent unclaimed guest order with a matching
    /// email and issues an authenticated session.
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

    /// <summary>
    /// Creates a single-use short-lived reset token for the account when it exists.
    /// Always completes successfully; callers respond identically regardless of whether
    /// the email was registered. Returns the raw token (null when no account matched) so
    /// the delivery layer can send it; it is never exposed to the requester.
    /// </summary>
    Task<string?> RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirms a password reset: validates the token (hash comparison, unexpired,
    /// single-use), sets the new password and revokes the customer's refresh families.
    /// </summary>
    Task<ErrorOr<Success>> ConfirmPasswordResetAsync(CustomerPasswordResetConfirmRequest request, CancellationToken cancellationToken = default);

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
}
