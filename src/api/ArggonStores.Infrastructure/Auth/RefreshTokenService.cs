using System.Security.Cryptography;
using System.Text;
using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;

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

    public async Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint)
    {
        var rawToken = Guid.NewGuid().ToString("N");
        var tokenHash = HashToken(rawToken);

        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = null,
            DeviceFingerprint = deviceFingerprint
        };

        await _refreshTokenRepository.AddAsync(refreshToken);
        await _unitOfWork.SaveChangesAsync();

        return new IssuedRefreshToken(rawToken, refreshToken);
    }

    public async Task<IssuedRefreshToken?> ValidateAndRotateAsync(string rawToken, string? deviceFingerprint)
    {
        var tokenHash = HashToken(rawToken);

        var storedToken = await _refreshTokenRepository.GetByHashAsync(tokenHash);
        if (storedToken is null)
            return null;

        if (storedToken.ExpiresAt.AddSeconds(60) < DateTime.UtcNow)
            return null;

        if (storedToken.RevokedAt is not null)
        {
            if (storedToken.ReplacedByTokenHash is not null)
            {
                await _refreshTokenRepository.RevokeAllForUserAsync(storedToken.UserId);
                await _unitOfWork.SaveChangesAsync();
            }
            return null;
        }

        var newRawToken = Guid.NewGuid().ToString("N");
        var newTokenHash = HashToken(newRawToken);

        var newToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = storedToken.UserId,
            TokenHash = newTokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = null,
            DeviceFingerprint = deviceFingerprint
        };

        storedToken.RevokedAt = DateTime.UtcNow;
        storedToken.ReplacedByTokenHash = newTokenHash;

        await _refreshTokenRepository.AddAsync(newToken);
        await _unitOfWork.SaveChangesAsync();

        return new IssuedRefreshToken(newRawToken, newToken);
    }

    public async Task RevokeAsync(string rawToken)
    {
        if (string.IsNullOrEmpty(rawToken)) return;
        var tokenHash = HashToken(rawToken);
        await _refreshTokenRepository.RevokeAsync(tokenHash);
        await _unitOfWork.SaveChangesAsync();
    }

    private static string HashToken(string rawToken)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
