namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for a cross-tab mutex shared by every browser tab of this app
/// (Web Locks API, <c>navigator.locks</c>). <see cref="ITokenManager"/> holds it
/// around the renewal POST so two tabs can never race on the same unrotated
/// persisted refresh head — the simultaneous race that trips the server's reuse
/// detection (spec-refresh-tokens-089) and revokes the whole token family,
/// logging out every tab and device.
/// </summary>
public interface ICrossTabLockService
{
    /// <summary>
    /// Runs <paramref name="work"/> while holding the named cross-tab lock: only
    /// one tab at a time executes the work for a given name. When the platform
    /// mutex is unavailable — a browser without <c>navigator.locks</c>, a JS
    /// interop or module-load failure, or a lock request refused before the work
    /// started — the work runs WITHOUT the mutex. Degradation is by contract:
    /// the renewal must never fail or deadlock because of the lock itself.
    /// </summary>
    Task<T> ExecuteWithLockAsync<T>(string name, Func<Task<T>> work);
}
