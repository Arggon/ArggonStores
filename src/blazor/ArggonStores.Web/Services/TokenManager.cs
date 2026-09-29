using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Services;

/// <summary>
/// Application-wide token lifecycle manager. Owns refresh single-flight
/// (SemaphoreSlim(1,1) with post-lock re-validation), a session generation
/// counter that invalidates in-flight refresh results on logout, and the
/// atomic token mutation entry point. Uses a raw (unauthenticated)
/// HttpClient for <c>/api/auth/refresh</c> — never <see cref="IApiClient"/>
/// — to avoid a circular dependency.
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
/// </remarks>
public class TokenManager : ITokenManager
{
    private readonly HttpClient _httpClient;
    private readonly IServiceProvider _serviceProvider;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private int _generation;

    public TokenManager(HttpClient httpClient, IServiceProvider serviceProvider, JsonSerializerOptions jsonOptions)
    {
        _httpClient = httpClient;
        _serviceProvider = serviceProvider;
        _jsonOptions = jsonOptions;
    }

    public async Task<bool> RefreshAsync(CancellationToken ct = default)
        => await RefreshForRestoreAsync(ct) is not null;

    /// <summary>
    /// The one lock every renewal POST funnels through — boot restore, proactive
    /// timer/relay, reactive 401 — so two callers can never POST the same
    /// unrotated head concurrently; that replay is what trips server-side reuse
    /// detection and revokes the family.
    /// </summary>
    public async Task<RefreshResponse?> RefreshForRestoreAsync(CancellationToken ct = default)
    {
        var authState = ResolveAuthState();

        var observedRefreshToken = await authState.GetPersistedRefreshTokenAsync();
        if (string.IsNullOrEmpty(observedRefreshToken))
            return null;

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

    private IAuthStateTokenMutator ResolveMutator() =>
        ResolveAuthState() as IAuthStateTokenMutator
        ?? throw new InvalidOperationException(
            $"The registered {nameof(IAuthState)} does not implement {nameof(IAuthStateTokenMutator)}.");
}
