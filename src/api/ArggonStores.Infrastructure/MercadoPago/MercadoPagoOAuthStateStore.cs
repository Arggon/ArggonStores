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
/// replicas, and single use of both the ticket and the state is enforced with one
/// conditional UPDATE each (no read-then-write race).
/// <para>
/// ADR-0008 / #1006 §1.3: this table is an explicit tenant-filter exempt. Callers that
/// purge or consume across stores must <c>RunAsPlatform</c> on the ambient
/// <c>ITenantContext</c> before querying (background refresh service already does).
/// Store-scoped issue/start paths rely on the JWT-set store tenant.
/// </para>
/// </summary>
public sealed class MercadoPagoOAuthStateStore : IMercadoPagoOAuthStateStore
{
    private const int TokenBytes = 32;
    private const int MaxTokenLength = 128;

    /// <summary>Consumed or expired rows are kept this long (for incident forensics and the issue rate limit), then purged.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly PosDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public MercadoPagoOAuthStateStore(PosDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<string?> IssueTicketAsync(Guid storeId, Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        await PurgeExpiredAsync(cancellationToken);

        // Rate limit per Manager and store (Security P3). Counted in the database, so it
        // holds across replicas; rows are retained for a day, revoked ones included.
        var windowStart = now - IMercadoPagoOAuthStateStore.IssueWindow;
        var recent = await _dbContext.MercadoPagoOAuthStates
            .CountAsync(s => s.StoreId == storeId && s.UserId == userId && s.CreatedAt > windowStart, cancellationToken);
        if (recent >= IMercadoPagoOAuthStateStore.MaxIssuesPerWindow)
        {
            return null;
        }

        // One flow in flight per Manager and store: revoke (burn, not delete, so the rate
        // limit still counts them) earlier unconsumed tickets and states.
        await _dbContext.MercadoPagoOAuthStates
            .Where(s => s.StoreId == storeId && s.UserId == userId && s.ConsumedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.ConsumedAt, now), cancellationToken);

        var ticket = NewToken();
        _dbContext.MercadoPagoOAuthStates.Add(new MercadoPagoOAuthState
        {
            Id = Guid.NewGuid(),
            TicketHash = Hash(ticket),
            StoreId = storeId,
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now.Add(IMercadoPagoOAuthStateStore.TicketLifetime)
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ticket;
    }

    public async Task<MercadoPagoOAuthStateIssue?> StartAsync(Guid storeId, string? ticket, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ticket) || ticket.Length > MaxTokenLength)
        {
            return null;
        }

        var ticketHash = Hash(ticket.Trim());
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var state = NewToken();
        var nonce = NewToken();
        var stateHash = Hash(state);
        var nonceHash = Hash(nonce);
        var stateExpiresAt = now.Add(IMercadoPagoOAuthStateStore.Lifetime);

        // Redeem the ticket in one conditional UPDATE: single use, unexpired, and only for
        // the store it was issued for.
        var redeemed = await _dbContext.MercadoPagoOAuthStates
            .Where(s => s.TicketHash == ticketHash
                && s.StoreId == storeId
                && s.StartedAt == null
                && s.ConsumedAt == null
                && s.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.StartedAt, now)
                .SetProperty(s => s.StateHash, stateHash)
                .SetProperty(s => s.BrowserNonceHash, nonceHash)
                .SetProperty(s => s.ExpiresAt, stateExpiresAt), cancellationToken);
        if (redeemed != 1)
        {
            return null;
        }

        var row = await _dbContext.MercadoPagoOAuthStates
            .AsNoTracking()
            .SingleAsync(s => s.TicketHash == ticketHash, cancellationToken);

        if (!await IsActiveManagerAsync(row.UserId, row.StoreId, cancellationToken))
        {
            await BurnAsync(row.Id, now, cancellationToken);
            return null;
        }

        return new MercadoPagoOAuthStateIssue(row.StoreId, row.UserId, state, nonce);
    }

    public async Task<MercadoPagoOAuthStateGrant?> ConsumeAsync(string? state, Func<Guid, string?> browserNonceForStore, CancellationToken cancellationToken = default)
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
        var browserNonce = browserNonceForStore(row.StoreId);
        if (string.IsNullOrEmpty(browserNonce)
            || browserNonce.Length > MaxTokenLength
            || row.BrowserNonceHash is null
            || !HashesEqual(Hash(browserNonce), row.BrowserNonceHash))
        {
            return null;
        }

        return await IsActiveManagerAsync(row.UserId, row.StoreId, cancellationToken)
            ? new MercadoPagoOAuthStateGrant(row.StoreId, row.UserId)
            : null;
    }

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = _timeProvider.GetUtcNow().UtcDateTime - Retention;
        return _dbContext.MercadoPagoOAuthStates
            .Where(s => s.ExpiresAt < cutoff || (s.ConsumedAt != null && s.ConsumedAt < cutoff))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private Task<bool> IsActiveManagerAsync(Guid userId, Guid storeId, CancellationToken cancellationToken) =>
        _dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId
                && u.StoreId == storeId
                && u.Role == UserRole.Manager
                && u.IsActive, cancellationToken);

    private Task<int> BurnAsync(Guid id, DateTime now, CancellationToken cancellationToken) =>
        _dbContext.MercadoPagoOAuthStates
            .Where(s => s.Id == id && s.ConsumedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.ConsumedAt, now), cancellationToken);

    private static string NewToken() => Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));

    private static bool HashesEqual(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
