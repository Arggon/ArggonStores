// Session hint (bug-storefront-session-budgets-lockout): the customer refresh token
// lives in an HttpOnly cookie, so the WASM client cannot tell whether a session may
// exist. The API writes a non-secret, script-readable marker cookie alongside it
// (ArggonStores.Shared.Account.AccountCookies.SessionHint) so the session bootstrap
// can skip the refresh exchange for guests instead of spending rate-limit permits on
// a guaranteed 401 (and logging console noise). Read-only: the API owns the cookie's
// lifecycle (set with the session cookie, cleared with it).
export function hasCookie(name) {
  return document.cookie
    .split(';')
    .some((entry) => entry.trim().startsWith(name + '='));
}
