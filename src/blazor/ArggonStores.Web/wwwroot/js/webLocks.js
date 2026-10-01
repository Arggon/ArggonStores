// Cross-tab mutex over the Web Locks API (navigator.locks).
//
// TokenManager serializes renewals inside one tab behind its single-flight lock,
// but two TABS each hold their own lock: two tabs renewing in the same instant
// can both POST the same unrotated persisted refresh head, and the second POST
// trips the server's reuse detection -> family revocation -> every tab and
// device logged out. navigator.locks hands the tab population that shares
// localStorage (same origin, same browser profile — exactly the tabs that share
// pos_refresh_token) one shared mutex, so renewals are serialized across tabs
// and the second POST always presents the head the first one rotated to.
//
// Contract used by WebLocksService (C#) for `requestLock(name, dotNetRef, opId)`:
//   - resolves true  -> the lock cycle ran the .NET callback (RunLockedAsync) to
//     completion; the C# side reads the work's outcome from the pending operation.
//   - resolves false -> navigator.locks is unavailable; the caller runs the work
//     WITHOUT the mutex, degrading to the pre-mutex behavior (never a deadlock).
//   - rejects        -> the lock could not be granted at all (environmental; the
//     .NET callback itself never rejects: RunLockedAsync always completes its
//     pending operation). The caller degrades the same way when the callback has
//     not started.
// The browser releases the lock when the holding tab closes or crashes, so a
// dead holder can never deadlock the surviving tabs.

export function requestLock(name, dotNetRef, operationId) {
    if (typeof navigator === 'undefined' || !navigator.locks) {
        return Promise.resolve(false);
    }

    return navigator.locks
        .request(name, () => dotNetRef.invokeMethodAsync('RunLockedAsync', operationId))
        .then(() => true);
}
