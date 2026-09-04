using System.Security.Cryptography;
using System.Text;
using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Infrastructure.Auth;

public class RefreshTokenService : IRefreshTokenService
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly JwtSettings _jwtSettings;

    public RefreshTokenService(
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        JwtSettings jwtSettings)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _jwtSettings = jwtSettings;
    }

    public async Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint, CancellationToken cancellationToken = default)
    {
        return await IssueAsync(token =>
        {
            token.UserId = userId;
            token.SubjectType = RefreshTokenSubjectType.Staff;
        }, deviceFingerprint, cancellationToken);
    }

    public async Task<IssuedRefreshToken> IssueCustomerRefreshTokenAsync(Guid customerId, string? deviceFingerprint, CancellationToken cancellationToken = default)
    {
        return await IssueAsync(token =>
        {
            token.CustomerId = customerId;
            token.SubjectType = RefreshTokenSubjectType.Customer;
        }, deviceFingerprint, cancellationToken);
    }

    public async Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint, CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(rawToken);

        var storedToken = await _refreshTokenRepository.GetByHashAsync(tokenHash, cancellationToken);
        if (storedToken is null)
            return null;

        if (storedToken.ExpiresAt.AddSeconds(60) < DateTime.UtcNow)
            return null;

        if (storedToken.RevokedAt is not null)
        {
            // Reuse detection: a token that was already rotated must never be presented
            // again. Revoke the whole family scoped to the token's subject so customer
            // and staff families stay independently revocable (design D6).
            if (storedToken.ReplacedByTokenHash is not null)
            {
                await RevokeFamilyForSubjectAsync(storedToken, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return null;
        }

        var newRawToken = GenerateRawToken();
        var newTokenHash = HashToken(newRawToken);

        var newToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = storedToken.UserId,
            CustomerId = storedToken.CustomerId,
            SubjectType = storedToken.SubjectType,
            TokenHash = newTokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = null,
            DeviceFingerprint = deviceFingerprint
        };

        storedToken.RevokedAt = DateTime.UtcNow;
        storedToken.ReplacedByTokenHash = newTokenHash;

        await _refreshTokenRepository.AddAsync(newToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new IssuedRefreshToken(newRawToken, newToken);
    }

    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(rawToken)) return;
        var tokenHash = HashToken(rawToken);
        await _refreshTokenRepository.RevokeAsync(tokenHash, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeFamilyAsync(string rawToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(rawToken)) return;

        var tokenHash = HashToken(rawToken);
        var storedToken = await _refreshTokenRepository.GetByHashAsync(tokenHash, cancellationToken);
        if (storedToken is null)
            return;

        await RevokeFamilyForSubjectAsync(storedToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        await _refreshTokenRepository.RevokeAllForCustomerAsync(customerId, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string rawKeepToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(rawKeepToken))
        {
            // No session token to preserve (non-cookie client): full sign-out matches
            // the password-reset behaviour.
            await RevokeAllForCustomerAsync(customerId, cancellationToken);
            return;
        }

        await _refreshTokenRepository.RevokeAllForCustomerExceptFamilyAsync(
            customerId, HashToken(rawKeepToken), cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<IssuedRefreshToken> IssueAsync(Action<RefreshToken> configureSubject, string? deviceFingerprint, CancellationToken cancellationToken)
    {
        var rawToken = GenerateRawToken();
        var tokenHash = HashToken(rawToken);

        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            TokenHash = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = null,
            DeviceFingerprint = deviceFingerprint
        };

        configureSubject(refreshToken);

        await _refreshTokenRepository.AddAsync(refreshToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new IssuedRefreshToken(rawToken, refreshToken);
    }

    private async Task RevokeFamilyForSubjectAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        if (token.SubjectType == RefreshTokenSubjectType.Customer)
        {
            if (token.CustomerId.HasValue)
                await _refreshTokenRepository.RevokeAllForCustomerAsync(token.CustomerId.Value, cancellationToken);
        }
        else if (token.UserId.HasValue)
        {
            await _refreshTokenRepository.RevokeAllForUserAsync(token.UserId.Value, cancellationToken);
        }
    }

    /// <summary>
    /// 256 bits of CSPRNG output, hex-encoded (64 chars) — same shape as the password
    /// reset tokens. The value is only ever persisted as its SHA-256 hash.
    /// </summary>
    private static string GenerateRawToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    private static string HashToken(string rawToken)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
