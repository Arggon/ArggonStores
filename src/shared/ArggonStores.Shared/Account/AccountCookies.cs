namespace ArggonStores.Shared.Account;

/// <summary>
/// Cookie names shared by the API and the WASM client for the customer session.
/// </summary>
public static class AccountCookies
{
    /// <summary>
    /// Non-secret, script-readable marker the API writes (and clears) together with the
    /// HttpOnly session cookie. The refresh token itself is unreadable by the client, so
    /// this hint is how the WASM bootstrap tells a returning shopper from a guest before
    /// spending a refresh exchange (and a rate-limit permit) on a guaranteed 401. It
    /// carries no credential, is never trusted by the API, and lives on the same domain
    /// and lifetime as the session cookie so the two cannot disagree.
    /// </summary>
    public const string SessionHint = "arggonstores.session";
}
