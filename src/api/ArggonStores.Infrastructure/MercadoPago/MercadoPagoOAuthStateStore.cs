using System.Security.Cryptography;
using System.Text;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.MercadoPago;

/// <summary>
/// PostgreSQL-backed <see cref="IMercadoPagoOAuthStateStore"/>: works across API
/// replicas, and single use is enforced with one conditional UPDATE (no read-then-write race).
/// </summary>
public sealed class MercadoPagoOAuthStateStore : IMercadoPagoOAuthStateStore
{
    private const int StateBytes = 32;

    private readonly PosDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MercadoPagoOAuthStateStore(PosDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<string> IssueAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Housekeeping: states are useless once expired; keep the table small.
        await _dbContext.MercadoPagoOAuthStates
            .Where(s => s.ExpiresAt < now.AddDays(-1))
            .ExecuteDeleteAsync(cancellationToken);

        var state = Base64UrlEncode(RandomNumberGenerator.GetBytes(StateBytes));
        _dbContext.MercadoPagoOAuthStates.Add(new MercadoPagoOAuthState
        {
            Id = Guid.NewGuid(),
            StateHash = Hash(state),
            StoreId = storeId,
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now.Add(IMercadoPagoOAuthStateStore.Lifetime)
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return state;
    }

    public async Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(state) || state.Length > 128)
        {
            return null;
        }

        var hash = Hash(state.Trim());
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var consumed = await _dbContext.MercadoPagoOAuthStates
            .Where(s => s.StateHash == hash && s.ConsumedAt == null && s.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.ConsumedAt, now), cancellationToken);
        if (consumed != 1)
        {
            return null;
        }

        var row = await _dbContext.MercadoPagoOAuthStates
            .AsNoTracking()
            .SingleAsync(s => s.StateHash == hash, cancellationToken);

        var initiatorStillManager = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == row.UserId
                && u.StoreId == row.StoreId
                && u.Role == UserRole.Manager
                && u.IsActive, cancellationToken);

        return initiatorStillManager ? new MercadoPagoOAuthStateGrant(row.StoreId, row.UserId) : null;
    }

    private static string Hash(string state) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
