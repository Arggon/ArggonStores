using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Auth;

public record IssuedRefreshToken(string RawToken, RefreshToken Token);

public interface IRefreshTokenService
{
    /// <summary>Issues a refresh token for a staff subject (UserId + SubjectType.Staff).</summary>
    Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint, CancellationToken cancellationToken = default);

    /// <summary>Issues a refresh token for a customer subject (CustomerId + SubjectType.Customer).</summary>
    Task<IssuedRefreshToken> IssueCustomerRefreshTokenAsync(Guid customerId, string? deviceFingerprint, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the raw token, marks it rotated and issues a child token that inherits
    /// the subject (UserId/CustomerId + SubjectType) of the parent. Reuse detection revokes
    /// the whole family scoped to the token's subject.
    /// </summary>
    Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint, CancellationToken cancellationToken = default);

    Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes every active token in the family the given raw token belongs to (all generations of its subject).</summary>
    Task RevokeFamilyAsync(string rawToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes all active refresh tokens of a customer (e.g. on refresh reuse detection; also the future self-service password reset, currently deferred).</summary>
    Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every active refresh token of the customer except the family the given
    /// raw token belongs to (e.g. on password change: other devices are signed out while
    /// the initiating session survives).
    /// </summary>
    Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string rawKeepToken, CancellationToken cancellationToken = default);
}
