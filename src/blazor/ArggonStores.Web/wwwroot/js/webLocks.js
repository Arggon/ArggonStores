






















export function requestLock(name, dotNetRef, operationId) {
    if (typeof navigator === 'undefined' || !navigator.locks) {
        return Promise.resolve(false);
    }

    return navigator.locks
        .request(name, () => dotNetRef.invokeMethodAsync('RunLockedAsync', operationId))
        .then(() => true);
}
