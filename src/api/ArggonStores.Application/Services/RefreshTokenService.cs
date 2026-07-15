using System.Security.Cryptography;
using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Application.Services;

public record IssuedRefreshToken(string RawToken, RefreshToken Token);

public class RefreshTokenService
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IConfiguration _configuration;

    public RefreshTokenService(
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        IConfiguration configuration)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _configuration = configuration;
    }

    public async Task<IssuedRefreshToken> IssueRefreshTokenAsync(Guid userId, string? deviceFingerprint)
    {
        var rawToken = Guid.NewGuid().ToString("N");
        var tokenHash = HashToken(rawToken);

        var expiryDays = int.TryParse(_configuration["Jwt:RefreshTokenExpiryDays"], out var days) ? days : 7;

        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(expiryDays),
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
        var expiryDays = int.TryParse(_configuration["Jwt:RefreshTokenExpiryDays"], out var days) ? days : 7;

        var newToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = storedToken.UserId,
            TokenHash = newTokenHash,
            ExpiresAt = DateTime.UtcNow.AddDays(expiryDays),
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
