using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Repositories;

public class RefreshTokenRepository : Repository<RefreshToken>, IRefreshTokenRepository
{
    public RefreshTokenRepository(PosDbContext context) : base(context)
    {
    }

    public async Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken ct = default)
    {
        return await _context.Set<RefreshToken>()
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);
    }

    public async Task RevokeAsync(string tokenHash, CancellationToken ct = default)
    {
        var token = await _context.Set<RefreshToken>()
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);

        if (token is not null)
        {
            token.RevokedAt = DateTime.UtcNow;
        }
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var activeTokens = await _context.Set<RefreshToken>()
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = DateTime.UtcNow;
        }
    }

    public async Task<int> PruneExpiredAsync(CancellationToken ct = default)
    {
        try
        {
            return await _context.Set<RefreshToken>()
                .Where(rt => rt.ExpiresAt < DateTime.UtcNow || rt.RevokedAt != null)
                .ExecuteDeleteAsync(ct);
        }
        catch (InvalidOperationException)
        {
            var expired = await _context.Set<RefreshToken>()
                .Where(rt => rt.ExpiresAt < DateTime.UtcNow || rt.RevokedAt != null)
                .ToListAsync(ct);

            var count = expired.Count;
            _context.Set<RefreshToken>().RemoveRange(expired);
            await _context.SaveChangesAsync(ct);
            return count;
        }
    }
}
