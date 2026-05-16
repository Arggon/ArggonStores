using Microsoft.JSInterop;
using ArggonStores.Web.Models;
using System.Text.Json;

namespace ArggonStores.Web.Services;

public class AuthState
{
    private readonly IJSInProcessRuntime _jsRuntime;

    public User? User { get; private set; }
    public string? Token { get; private set; }
    public string? StoreId { get; private set; }

    public event Action? OnChange;

    public AuthState(IJSRuntime jsRuntime)
    {
        _jsRuntime = (IJSInProcessRuntime)jsRuntime;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var token = await LocalStorage.GetItemAsStringAsync(_jsRuntime, "pos_token");
            var userJson = await LocalStorage.GetItemAsStringAsync(_jsRuntime, "pos_user");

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

        await LocalStorage.SetItemAsync(_jsRuntime, "pos_token", response.Token);
        await LocalStorage.SetItemAsync(_jsRuntime, "pos_user", JsonSerializer.Serialize(response.User));

        NotifyStateChanged();
    }

    public async Task Logout()
    {
        Token = null;
        User = null;
        StoreId = null;

        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_token");
        await LocalStorage.RemoveItemAsync(_jsRuntime, "pos_user");

        NotifyStateChanged();
    }

    public bool IsAuthenticated => !string.IsNullOrEmpty(Token);

    public bool IsManager => User?.Role == "Manager";

    private void NotifyStateChanged() => OnChange?.Invoke();
}