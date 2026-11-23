using ArggonStores.Shared.Auth;

namespace ArggonStores.Web.Services.Abstractions;





public interface ITokenManager
{












    Task<bool> RefreshAsync(CancellationToken ct = default);










    Task<RefreshResponse?> RefreshForRestoreAsync(CancellationToken ct = default);


    void UpdateTokens(string? accessToken, string? refreshToken);













    Task RevokeCurrentHeadAsync();







    Task InvalidateSessionAsync();
}
