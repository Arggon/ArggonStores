using Microsoft.AspNetCore.Components;
using ArggonStores.Shared.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.JSInterop;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class AuthState : IAuthState, IAuthStateTokenMutator
{
    private readonly IJSRuntime _jsRuntime;
    private readonly HttpClient _httpClient;
    private readonly ITokenManager _tokenManager;
    private readonly IBroadcastChannelService _broadcastChannel;
    private readonly NavigationManager _navigation;
    private readonly IQueryCacheService _queryCache;
    private Timer? _refreshTimer;
    private Action<string>? _onBroadcastMessage;
    private static readonly JsonWebTokenHandler _jwtHandler = new();

    public UserDto? User { get; private set; }
    public string? AccessToken { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? StoreId { get; private set; }

    public event Action? OnChange;
    public event Action? OnRefreshNeeded;

    public AuthState(IJSRuntime jsRuntime, HttpClient httpClient, ITokenManager tokenManager, IBroadcastChannelService broadcastChannel, NavigationManager navigation, IQueryCacheService queryCache)
    {
        _jsRuntime = jsRuntime;
        _httpClient = httpClient;
        _tokenManager = tokenManager;
        _broadcastChannel = broadcastChannel;
        _navigation = navigation;
        _queryCache = queryCache;
    }

    /// <inheritdoc cref="IAuthStateTokenMutator" />
    void IAuthStateTokenMutator.SetTokens(string? accessToken, string? refreshToken)
    {
        AccessToken = accessToken;
        RefreshToken = refreshToken;
    }

    private bool _initialized;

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
                    if (!IsAuthenticated && !string.IsNullOrEmpty(RefreshToken))
                    {
                        OnRefreshNeeded?.Invoke();
                    }
                }
            };
            _broadcastChannel.OnMessage += _onBroadcastMessage;

            var refreshToken = await LocalStorage.GetItemAsStringAsync(_jsRuntime, "pos_refresh_token");
            if (!string.IsNullOrEmpty(refreshToken))
            {
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
                    {
                        Content = JsonContent.Create(new { refreshToken })
                    };
                    var response = await _httpClient.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        var refreshResponse = await response.Content.ReadFromJsonAsync<RefreshResponse>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (refreshResponse != null)
                        {
                            _tokenManager.UpdateTokens(refreshResponse.AccessToken, refreshResponse.RefreshToken);
                            User = refreshResponse.User;
                            StoreId = User.StoreId?.ToString();
                            await PersistRefreshTokenAsync(refreshResponse.RefreshToken);
                            ScheduleRefresh(GetRefreshDelay());
                            NotifyStateChanged();
                        }
                    }
                    else
                    {
                        await ClearRefreshTokenAsync();
                        _navigation.NavigateTo(AppRoutes.Login);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _initialized = false;
                    Console.WriteLine($"AUTH: refresh failed: {ex.Message}");
                    await ClearRefreshTokenAsync();
                    _navigation.NavigateTo(AppRoutes.Login);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _initialized = false;
            Console.WriteLine($"AUTH: init failed: {ex.Message}");
        }
    }

    public async Task LoginWithResponseAsync(LoginResponse response)
    {
        _queryCache.ClearAll();

        _tokenManager.UpdateTokens(response.AccessToken, response.RefreshToken);
        User = response.User;
        StoreId = response.User.StoreId?.ToString();

        await PersistRefreshTokenAsync(response.RefreshToken);
        ScheduleRefresh(GetRefreshDelay());

        NotifyStateChanged();

        await _broadcastChannel.PostMessageAsync("logged-in");
    }

    public async Task Logout()
    {
        try
        {
            var refreshToken = RefreshToken;
            if (!string.IsNullOrEmpty(refreshToken))
            {
                var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
                {
                    Content = JsonContent.Create(new { refreshToken })
                };
                await _httpClient.SendAsync(request);
            }
        }
        catch
        {
        }

        _queryCache.ClearAll();

        await _tokenManager.InvalidateSessionAsync();
        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_token");
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_user");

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
            OnRefreshNeeded?.Invoke();
        }, null, delay, Timeout.InfiniteTimeSpan);
    }

    public void CancelRefresh()
    {
        _refreshTimer?.Dispose();
        _refreshTimer = null;
    }

    public async Task PersistRefreshTokenAsync(string refreshToken)
    {
        await LocalStorage.SetItemAsync(_jsRuntime, "pos_refresh_token", refreshToken);
    }

    private async Task ClearRefreshTokenAsync()
    {
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_refresh_token");
    }

    private async Task MigrateFromOldFormatAsync()
    {
        var oldToken = await LocalStorage.GetItemAsStringAsync(_jsRuntime, "pos_token");
        if (!string.IsNullOrEmpty(oldToken))
        {
            await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_token");
            await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_user");
        }
    }

    private async Task HandleRemoteLogoutAsync()
    {
        _queryCache.ClearAll();

        await _tokenManager.InvalidateSessionAsync();
        _tokenManager.UpdateTokens(null, null);
        User = null;
        StoreId = null;

        CancelRefresh();

        await ClearRefreshTokenAsync();
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_token");
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_user");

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
        catch
        {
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

    private void NotifyStateChanged() => OnChange?.Invoke();
}
