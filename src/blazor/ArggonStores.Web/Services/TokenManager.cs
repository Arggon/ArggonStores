using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Auth;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Services;







































public class TokenManager : ITokenManager
{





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



            var currentRefreshToken = await authState.GetPersistedRefreshTokenAsync();
            if (string.IsNullOrEmpty(currentRefreshToken))
                return null;

            if (!string.Equals(currentRefreshToken, observedRefreshToken, StringComparison.Ordinal))
            {



                if (string.Equals(authState.RefreshToken, currentRefreshToken, StringComparison.Ordinal))
                {






                    return new RefreshResponse
                    {
                        AccessToken = authState.AccessToken ?? string.Empty,
                        RefreshToken = currentRefreshToken,
                        User = authState.User ?? new UserDto()
                    };
                }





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
