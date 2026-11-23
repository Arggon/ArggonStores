using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class AuthState : IAuthState, IAuthStateTokenMutator
{




    internal const string RefreshTokenStorageKey = "pos_refresh_token";

    private readonly LocalStorage _storage;
    private readonly ITokenManager _tokenManager;
    private readonly IBroadcastChannelService _broadcastChannel;
    private readonly IQueryCacheService _queryCache;
    private readonly ILogger<AuthState> _logger;
    private Timer? _refreshTimer;
    private Action<string>? _onBroadcastMessage;
    private static readonly JsonWebTokenHandler _jwtHandler = new();

    public UserDto? User { get; private set; }
    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? StoreId { get; private set; }

    public event Action? OnChange;
    public event Action? OnRefreshNeeded;




    public AuthState(LocalStorage storage, ITokenManager tokenManager, IBroadcastChannelService broadcastChannel, IQueryCacheService queryCache, ILogger<AuthState> logger)
    {
        _storage = storage;
        _tokenManager = tokenManager;
        _broadcastChannel = broadcastChannel;
        _queryCache = queryCache;
        _logger = logger;
    }


    void IAuthStateTokenMutator.SetTokens(string? accessToken, string? refreshToken)
    {
        AccessToken = accessToken;
        RefreshToken = refreshToken;
    }

    private bool _initialized;









    private int _remoteLogoutHandled;

    public async Task InitializeAsync()
    {
        if (_initialized) return;

        try
        {
            await MigrateFromOldFormatAsync();
            _initialized = true;

            await _broadcastChannel.InitializeAsync();
            _onBroadcastMessage = (type) =>
            {
                if (type == "logged-out")
                {
                    _ = HandleRemoteLogoutAsync();
                }
                else if (type == "logged-in")
                {
                    _ = HandleRemoteLoginAsync();
                }
            };
            _broadcastChannel.OnMessage += _onBroadcastMessage;

            var refreshToken = await GetPersistedRefreshTokenAsync();
            if (!string.IsNullOrEmpty(refreshToken))
            {
                try
                {






                    var refreshResponse = await _tokenManager.RefreshForRestoreAsync();
                    if (Interlocked.Exchange(ref _remoteLogoutHandled, 0) != 0)
                    {



                        return;
                    }
                    if (refreshResponse is not null)
                    {
                        User = refreshResponse.User;
                        StoreId = User?.StoreId?.ToString();
                        NotifyStateChanged();
                    }
                    else
                    {





                        await ClearRefreshTokenAsync();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _initialized = false;
                    _logger.LogWarning(ex, "Token refresh failed during initialization");
                    await ClearRefreshTokenAsync();
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _initialized = false;
            _logger.LogWarning(ex, "Auth initialization failed");
        }
    }

    public async Task LoginWithResponseAsync(LoginResponse response)
    {
        _queryCache.ClearAll();



        await PersistRefreshTokenAsync(response.RefreshToken);
        _tokenManager.UpdateTokens(response.AccessToken, response.RefreshToken);
        User = response.User;
        StoreId = response.User.StoreId?.ToString();

        ScheduleRefresh(GetRefreshDelay());

        NotifyStateChanged();

        await _broadcastChannel.PostMessageAsync("logged-in");
    }

    public async Task Logout()
    {







        await _tokenManager.RevokeCurrentHeadAsync();

        _queryCache.ClearAll();

        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await _storage.RemoveItemAsync("pos_token");
        await _storage.RemoveItemAsync("pos_user");

        NotifyStateChanged();

        await _broadcastChannel.PostMessageAsync("logged-out");
    }

    public bool IsAuthenticated => !string.IsNullOrEmpty(AccessToken);

    public bool IsManager => User?.Role == "Manager";

    public void ScheduleRefresh(TimeSpan delay)
    {
        _refreshTimer?.Dispose();
        _refreshTimer = new Timer(async _ =>
        {
            NotifyRefreshNeeded();
        }, null, delay, Timeout.InfiniteTimeSpan);
    }

    public void CancelRefresh()
    {
        _refreshTimer?.Dispose();
        _refreshTimer = null;
    }

    public async Task PersistRefreshTokenAsync(string refreshToken)
    {
        await _storage.SetItemAsync(RefreshTokenStorageKey, refreshToken);
    }


    public async Task<string?> GetPersistedRefreshTokenAsync()
    {
        try
        {
            var stored = await _storage.GetItemAsStringAsync(RefreshTokenStorageKey);


            return string.IsNullOrEmpty(stored) ? null : stored;
        }
        catch (Exception ex)
        {


            _logger.LogWarning(ex, "Could not read the persisted refresh token; using the in-memory value");
            return RefreshToken;
        }
    }

    private async Task ClearRefreshTokenAsync()
    {
        await _storage.RemoveItemAsync(RefreshTokenStorageKey);
    }

    private async Task MigrateFromOldFormatAsync()
    {
        var oldToken = await _storage.GetItemAsStringAsync("pos_token");
        if (!string.IsNullOrEmpty(oldToken))
        {
            await _storage.RemoveItemAsync("pos_token");
            await _storage.RemoveItemAsync("pos_user");
        }
    }









    private async Task HandleRemoteLoginAsync()
    {
        if (IsAuthenticated) return;

        var persistedRefreshToken = await GetPersistedRefreshTokenAsync();
        if (!string.IsNullOrEmpty(persistedRefreshToken))
        {
            NotifyRefreshNeeded();
        }
    }





    private async Task HandleRemoteLogoutAsync()
    {



        Volatile.Write(ref _remoteLogoutHandled, 1);

        _queryCache.ClearAll();





        await _tokenManager.RevokeCurrentHeadAsync();

        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await _storage.RemoveItemAsync("pos_token");
        await _storage.RemoveItemAsync("pos_user");

        NotifyStateChanged();
    }

    public TimeSpan GetRefreshDelay()
    {
        if (string.IsNullOrEmpty(AccessToken))
            return TimeSpan.FromHours(6);

        try
        {
            var token = _jwtHandler.ReadJsonWebToken(AccessToken);
            var expDate = token.ValidTo;
            if (expDate != DateTime.MinValue)
            {
                var remaining = expDate - DateTime.UtcNow;
                if (remaining > TimeSpan.Zero)
                {
                    var delay = remaining * 0.75;
                    if (delay > TimeSpan.Zero)
                        return delay;
                }
            }
        }
        catch (Exception ex)
        {


            _logger.LogWarning(ex, "Could not compute refresh delay from access token; using default delay");
        }

        return TimeSpan.FromHours(6);
    }

    public void Dispose()
    {
        _refreshTimer?.Dispose();
        if (_onBroadcastMessage != null)
        {
            _broadcastChannel.OnMessage -= _onBroadcastMessage;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();
        await _broadcastChannel.DisposeAsync();
        GC.SuppressFinalize(this);
    }



    private void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, _logger, nameof(AuthState));




    private void NotifyRefreshNeeded() => GuardedOnChange.Invoke(OnRefreshNeeded, _logger, nameof(AuthState));
}
