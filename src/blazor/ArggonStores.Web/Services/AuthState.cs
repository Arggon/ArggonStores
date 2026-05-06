using Microsoft.JSInterop;
using ArggonStores.Web.Models;
using System.Text.Json;

namespace ArggonStores.Web.Services;

public class AuthState
{
    private readonly IJSRuntime _jsRuntime;

    public User? User { get; private set; }
    public string? Token { get; private set; }
    public string? StoreId { get; private set; }

    public event Action? OnChange;

    public AuthState(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var token = await _jsRuntime.InvokeAsync<string?>("localStorageHelper.getItem", "pos_token");
            var userJson = await _jsRuntime.InvokeAsync<string?>("localStorageHelper.getItem", "pos_user");

            if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(userJson))
            {
                var user = JsonSerializer.Deserialize<User>(userJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (user != null)
                {
                    Token = token;
                    User = user;
                    StoreId = user.StoreId;
                    NotifyStateChanged();
                }
            }
        }
        catch
        {
        }
    }

    public async Task LoginAsync(LoginRequest credentials)
    {
        throw new InvalidOperationException("Use LoginWithResponseAsync instead");
    }

    public async Task LoginWithResponseAsync(LoginResponse response)
    {
        Token = response.Token;
        User = response.User;
        StoreId = response.User.StoreId;

        await _jsRuntime.InvokeVoidAsync("localStorageHelper.setItem", "pos_token", response.Token);
        await _jsRuntime.InvokeVoidAsync("localStorageHelper.setItem", "pos_user", JsonSerializer.Serialize(response.User));

        NotifyStateChanged();
    }

    public void Logout()
    {
        Token = null;
        User = null;
        StoreId = null;

        _jsRuntime.InvokeVoidAsync("localStorageHelper.removeItem", "pos_token");
        _jsRuntime.InvokeVoidAsync("localStorageHelper.removeItem", "pos_user");

        NotifyStateChanged();
    }

    public bool IsAuthenticated => !string.IsNullOrEmpty(Token);

    public bool IsManager => User?.Role == "Manager";

    private void NotifyStateChanged() => OnChange?.Invoke();
}
