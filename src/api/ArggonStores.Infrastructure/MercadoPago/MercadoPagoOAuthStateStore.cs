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
    private const int NonceBytes = 32;
    private const int MaxTokenLength = 128;

    /// <summary>Consumed or expired rows are kept this long (for incident forensics), then purged.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly PosDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MercadoPagoOAuthStateStore(PosDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<MercadoPagoOAuthStateIssue> IssueAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await PurgeExpiredAsync(cancellationToken);

        // One flow in flight per Manager and store: revoke earlier unconsumed states so
        // repeated authorize calls cannot pile up live rows (Security P3-2).
        await _dbContext.MercadoPagoOAuthStates
            .Where(s => s.StoreId == storeId && s.UserId == userId && s.ConsumedAt == null)
            .ExecuteDeleteAsync(cancellationToken);

        var state = Base64UrlEncode(RandomNumberGenerator.GetBytes(StateBytes));
        var nonce = Base64UrlEncode(RandomNumberGenerator.GetBytes(NonceBytes));
        _dbContext.MercadoPagoOAuthStates.Add(new MercadoPagoOAuthState
        {
            Id = Guid.NewGuid(),
            StateHash = Hash(state),
            BrowserNonceHash = Hash(nonce),
            StoreId = storeId,
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now.Add(IMercadoPagoOAuthStateStore.Lifetime)
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new MercadoPagoOAuthStateIssue(state, nonce);
    }

    public async Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, string? browserNonce, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(state) || state.Length > MaxTokenLength)
        {
            return null;
        }

        var hash = Hash(state.Trim());
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Burn the state first, in one conditional UPDATE (single use, no TOCTOU). It is
        // burned even when the browser nonce turns out to be missing or wrong, so a state
        // delivered to another browser can never be retried.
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

        // No fallback: a missing or mismatched browser nonce is a rejection.
        if (string.IsNullOrEmpty(browserNonce)
            || browserNonce.Length > MaxTokenLength
            || !HashesEqual(Hash(browserNonce), row.BrowserNonceHash))
        {
            return null;
        }

        var initiatorStillManager = await _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == row.UserId
                && u.StoreId == row.StoreId
                && u.Role == UserRole.Manager
                && u.IsActive, cancellationToken);

        return initiatorStillManager ? new MercadoPagoOAuthStateGrant(row.StoreId, row.UserId) : null;
    }

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = _timeProvider.GetUtcNow().UtcDateTime - Retention;
        return _dbContext.MercadoPagoOAuthStates
            .Where(s => s.ExpiresAt < cutoff || (s.ConsumedAt != null && s.ConsumedAt < cutoff))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static bool HashesEqual(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private static string Hash(string state) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
