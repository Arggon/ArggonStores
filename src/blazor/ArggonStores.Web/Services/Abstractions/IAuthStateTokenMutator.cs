namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Internal mutation contract for <see cref="IAuthState"/> token storage.
/// Implemented explicitly by <see cref="AuthState"/>; only the token manager
/// (and legacy writers pending migration) should cast to this — the public
/// <see cref="IAuthState"/> surface is read-only.
/// </summary>
internal interface IAuthStateTokenMutator
{
    /// <summary>Atomically replaces the stored access and refresh token pair.</summary>
    void SetTokens(string? accessToken, string? refreshToken);
}
