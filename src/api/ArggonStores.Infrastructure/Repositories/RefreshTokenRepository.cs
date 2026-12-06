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
        await RevokeAllActiveAsync(rt => rt.UserId == userId, ct);
    }

    public async Task RevokeAllForStoreUsersAsync(Guid storeId, CancellationToken ct = default)
    {
        await RevokeAllActiveAsync(
            rt => rt.UserId != null && _context.Set<User>().Any(u => u.Id == rt.UserId && u.StoreId == storeId),
            ct);
    }

    public async Task RevokeAllForCustomerAsync(Guid customerId, CancellationToken ct = default)
    {
        await RevokeAllActiveAsync(rt => rt.CustomerId == customerId, ct);
    }

    public async Task<List<RefreshToken>> GetByCustomerAsync(Guid customerId, CancellationToken ct = default)
    {
        return await _context.Set<RefreshToken>()
            .AsNoTracking()
            .Where(rt => rt.CustomerId == customerId)
            .OrderByDescending(rt => rt.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task ForgetDeviceFingerprintsForCustomerAsync(Guid customerId, CancellationToken ct = default)
    {
        await _context.Set<RefreshToken>()
            .Where(rt => rt.CustomerId == customerId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(rt => rt.DeviceFingerprint, (string?)null),
                ct);
    }

    public async Task RevokeAllForCustomerExceptFamilyAsync(Guid customerId, string keepTokenHash, CancellationToken ct = default)
    {
        var tokens = await _context.Set<RefreshToken>()
            .Where(rt => rt.CustomerId == customerId)
            .ToListAsync(ct);

        var byHash = tokens.ToDictionary(rt => rt.TokenHash);
        var keepFamily = new HashSet<string>();

        var forward = byHash.GetValueOrDefault(keepTokenHash);
        while (forward is not null && keepFamily.Add(forward.TokenHash))
            forward = forward.ReplacedByTokenHash is null ? null : byHash.GetValueOrDefault(forward.ReplacedByTokenHash);

        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var token in tokens)
            {
                if (keepFamily.Contains(token.TokenHash)
                    || token.ReplacedByTokenHash is null
                    || !keepFamily.Contains(token.ReplacedByTokenHash))
                {
                    continue;
                }

                keepFamily.Add(token.TokenHash);
                changed = true;
            }
        }

        foreach (var token in tokens.Where(rt => rt.RevokedAt == null && !keepFamily.Contains(rt.TokenHash)))
        {
            token.RevokedAt = DateTime.UtcNow;
        }
    }

    private async Task RevokeAllActiveAsync(System.Linq.Expressions.Expression<Func<RefreshToken, bool>> predicate, CancellationToken ct)
    {
        var activeTokens = await _context.Set<RefreshToken>()
            .Where(predicate)
            .Where(rt => rt.RevokedAt == null)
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
