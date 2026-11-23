
namespace ArggonStores.Web.Services.Abstractions;





public interface IAuthState : IDisposable, IAsyncDisposable
{

    UserDto? User { get; }

    string? AccessToken { get; }

    string? RefreshToken { get; }

    string? StoreId { get; }

    bool IsAuthenticated { get; }

    bool IsManager { get; }


    event Action? OnChange;






    event Action? OnRefreshNeeded;


    Task InitializeAsync();

    Task LoginWithResponseAsync(LoginResponse response);






    Task Logout();

    void ScheduleRefresh(TimeSpan delay);

    void CancelRefresh();

    Task PersistRefreshTokenAsync(string refreshToken);












    Task<string?> GetPersistedRefreshTokenAsync();

    TimeSpan GetRefreshDelay();
}
