using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Application-wide token lifecycle manager. Owns refresh single-flight
/// (SemaphoreSlim(1,1) with post-lock re-validation), a session generation
/// counter that invalidates in-flight refresh results on logout, the atomic
/// token mutation entry point, and the lock-held server revoke of the current
/// refresh head on logout (<see cref="RevokeCurrentHeadAsync"/>). Uses a raw
/// (unauthenticated) HttpClient for <c>/api/auth/refresh</c> and
/// <c>/api/auth/logout</c> — never <see cref="IApiClient"/> — to avoid a
/// circular dependency.
/// </summary>
/// <remarks>
/// Registered as a singleton. Collaborators are resolved per operation from
/// the root <see cref="IServiceProvider"/> (not a child scope): Blazor WASM
/// resolves services from the root provider, so a child scope would produce
/// a different <see cref="IAuthState"/> instance than the one the UI uses.
/// <para>
/// The persisted refresh token (<c>pos_refresh_token</c>) is the cross-tab
/// single source of truth: every refresh call re-reads it before posting, so a
/// rotation performed by another tab is adopted instead of replayed from a
/// stale in-memory copy (a replay would trip the server's reuse detection and
/// revoke the whole token family, logging out every tab and device). Access
/// tokens stay per-tab and memory-only, so a tab whose head was rotated by a
/// sibling still performs its own refresh — with the current head — to obtain
/// its own access token.
/// </para>
/// <para>
/// Cross-tab simultaneity (task-cross-tab-refresh-simultaneous-race): two tabs
/// renewing in the same instant each hold only their own in-tab lock, so both
/// could still POST the same unrotated head and the second POST would trip the
/// server's reuse detection. The renewal therefore runs inside a cross-tab Web
/// Locks mutex (<see cref="ICrossTabLockService"/>) wrapped AROUND the in-tab
/// lock — cross-tab acquisition then in-tab acquisition, never the reverse, so
/// no lock-ordering cycle exists with the logout paths (which take only the
/// in-tab lock). When the platform mutex is unavailable the renewal degrades to
/// the pre-mutex behavior (see <see cref="ICrossTabLockService"/>): it never
/// fails or deadlocks because of the lock.
/// </para>
/// </remarks>
public class TokenManager : ITokenManager
{
    /// <summary>
    /// Name of the cross-tab renewal mutex. Web Locks are scoped per origin and
    /// browser profile — exactly the scope that shares
    /// <see cref="AuthState.RefreshTokenStorageKey"/> — so one name is enough.
    /// </summary>
    private const string CrossTabRefreshLockName = "arggonstores:auth:refresh";

    private readonly HttpClient _httpClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly ICrossTabLockService _crossTabLock;
    private int _generation;

    public TokenManager(
        HttpClient httpClient,
        IServiceProvider serviceProvider,
        JsonSerializerOptions jsonOptions,
        ICrossTabLockService crossTabLock)
    {
        _httpClient = httpClient;
        _serviceProvider = serviceProvider;
        _jsonOptions = jsonOptions;
        _crossTabLock = crossTabLock;
    }

    public async Task<bool> RefreshAsync(CancellationToken ct = default)
        => await RefreshForRestoreAsync(ct) is not null;

    /// <summary>
    /// The one lock every renewal POST funnels through — boot restore, proactive
    /// timer/relay, reactive 401 — so two callers can never POST the same
    /// unrotated head concurrently; that replay is what trips server-side reuse
    /// detection and revokes the family.
    /// <para>
    /// Two lock layers, always in this order: the cross-tab Web Locks mutex
    /// first (one renewal at a time across every tab sharing the persisted
    /// head), then the in-tab single-flight lock, then the post-lock
    /// re-validation. The observed head is read BEFORE the cross-tab mutex on
    /// purpose: a caller that queued behind a rotation must observe
    /// observed != current to reach the shared-pair branch below instead of
    /// POSTing a needless extra rotation — reading it inside the mutex would
    /// turn every same-tab waiter into a fresh POST.
    /// </para>
    /// </summary>
    public async Task<RefreshResponse?> RefreshForRestoreAsync(CancellationToken ct = default)
    {
        var authState = ResolveAuthState();

        var observedRefreshToken = await authState.GetPersistedRefreshTokenAsync();
        if (string.IsNullOrEmpty(observedRefreshToken))
            return null;

        return await _crossTabLock.ExecuteWithLockAsync(
            CrossTabRefreshLockName,
            () => RefreshUnderLocksAsync(authState, observedRefreshToken, ct));
    }

    private async Task<RefreshResponse?> RefreshUnderLocksAsync(
        IAuthState authState,
        string observedRefreshToken,
        CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            // Post-lock re-validation against the persisted head: a different value
            // means another actor — a queued caller in this tab or a refresh in
            // another tab — rotated it while this caller waited.
            var currentRefreshToken = await authState.GetPersistedRefreshTokenAsync();
            if (string.IsNullOrEmpty(currentRefreshToken))
                return null;

            if (!string.Equals(currentRefreshToken, observedRefreshToken, StringComparison.Ordinal))
            {
                // Same-tab rotation: the in-memory pair was updated together with
                // storage, so this caller already holds the fresh access token and
                // must not POST again.
                if (string.Equals(authState.RefreshToken, currentRefreshToken, StringComparison.Ordinal))
                {
                    // Same-tab rotation while this caller waited: the in-memory pair is
                    // already fresh, so hand back the live tokens instead of POSTing
                    // again. User can only be whatever this tab already holds — a boot
                    // caller in this rare race restores with it (or an empty user) and
                    // the head stays valid; clearing it would kill the other tab's
                    // rotation.
                    return new RefreshResponse
                    {
                        AccessToken = authState.AccessToken ?? string.Empty,
                        RefreshToken = currentRefreshToken,
                        User = authState.User ?? new UserDto()
                    };
                }

                // Another tab rotated the persisted head: fall through and refresh
                // with it. Access tokens are per-tab and never broadcast, so this
                // tab still needs its own; presenting the stale token instead would
                // trip server-side reuse detection and revoke the whole family.
            }

            var generationAtStart = Volatile.Read(ref _generation);

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
            {
                Content = JsonContent.Create(new { refreshToken = currentRefreshToken })
            };
            using var response = await _httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var result = await response.Content.ReadFromJsonAsync<RefreshResponse>(_jsonOptions, ct);
            if (result is null)
                return null;

            // Logout raced the in-flight refresh: discard the result and
            // never resurrect a cleared session.
            if (Volatile.Read(ref _generation) != generationAtStart)
                return null;

            await ApplyResultAsync(authState, result);
            return result;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void UpdateTokens(string? accessToken, string? refreshToken)
    {
        ResolveMutator().SetTokens(accessToken, refreshToken);
    }

    /// <summary>
    /// Revokes the current persisted refresh head server-side
    /// (<c>/api/auth/logout</c>) and invalidates the session generation, both
    /// inside one critical section of the refresh lock. bug-logout-revokes-a-stale-persisted-refresh-head:
    /// the logout endpoint is row-scoped (it revokes only the presented token),
    /// so a head read outside the lock can be stale the moment it is sent — an
    /// in-flight rotation makes the revoke a server-side no-op and the live head
    /// survives logout. Holding the lock across read + POST closes that race:
    /// any refresh either fully applied first (this revoke then presents the
    /// rotated head) or runs after (re-reads the cleared store and never POSTs).
    /// The generation invalidation rides the same critical section, replacing the
    /// separate <see cref="InvalidateSessionAsync"/> step on the logout paths.
    /// </summary>
    public async Task RevokeCurrentHeadAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            var authState = ResolveAuthState();
            var currentHead = await authState.GetPersistedRefreshTokenAsync();

            if (!string.IsNullOrEmpty(currentHead))
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
                    {
                        Content = JsonContent.Create(new { refreshToken = currentHead })
                    };
                    using var response = await _httpClient.SendAsync(request);
                    if (!response.IsSuccessStatusCode)
                    {
                        ResolveLogger().LogWarning(
                            "Logout revoke of the current refresh head returned {StatusCode}; continuing local logout",
                            response.StatusCode);
                    }
                }
                catch (Exception ex)
                {
                    // Best-effort by contract: logout must always complete locally
                    // even when the server call fails.
                    ResolveLogger().LogWarning(ex, "Server-side revoke of the current refresh head failed; continuing local logout");
                }
            }

            Interlocked.Increment(ref _generation);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// Invalidates the session generation while holding the refresh lock, so
    /// an in-flight refresh cannot apply tokens after (or race with) the
    /// invalidation: either the refresh finishes applying first and the
    /// caller clears state afterwards, or the generation bump lands first
    /// and the refresh result is discarded by the post-lock generation check.
    /// </summary>
    public async Task InvalidateSessionAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            Interlocked.Increment(ref _generation);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task ApplyResultAsync(IAuthState authState, RefreshResponse result)
    {
        // Persist the rotated head before exposing it in memory: storage is the
        // cross-tab source of truth, and a memory-ahead-of-storage window could
        // make another tab replay the already-rotated token (reuse detection).
        await authState.PersistRefreshTokenAsync(result.RefreshToken);
        ResolveMutator().SetTokens(result.AccessToken, result.RefreshToken);
        authState.ScheduleRefresh(authState.GetRefreshDelay());
    }

    private IAuthState ResolveAuthState() =>
        _serviceProvider.GetRequiredService<IAuthState>();

    private ILogger ResolveLogger() =>
        _serviceProvider.GetService<ILogger<TokenManager>>()
        ?? NullLogger<TokenManager>.Instance;

    private IAuthStateTokenMutator ResolveMutator() =>
        ResolveAuthState() as IAuthStateTokenMutator
        ?? throw new InvalidOperationException(
            $"The registered {nameof(IAuthState)} does not implement {nameof(IAuthStateTokenMutator)}.");
}
