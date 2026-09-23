namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Whether the customer refresh cookie may exist. The token itself is HttpOnly, so the
/// client cannot inspect it; the API writes a non-secret, script-readable hint cookie
/// next to it (<see cref="ArggonStores.Shared.Account.AccountCookies.SessionHint"/>).
/// </summary>
public interface ISessionHint
{
    /// <summary>
    /// True when the hint cookie is present (a session may exist), false for a guest.
    /// Implementations SHALL fail open: when the hint cannot be read, return true so the
    /// caller keeps its previous behavior (attempt the refresh) instead of silently
    /// dropping a live session.
    /// </summary>
    ValueTask<bool> HasSessionHintAsync();
}
