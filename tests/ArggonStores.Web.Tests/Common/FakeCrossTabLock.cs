using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Fake <see cref="ICrossTabLockService"/> with the two behaviors the token
/// tests need, in one place:
/// <list type="bullet">
/// <item><b><see cref="Mode.Inline"/></b>: runs the work immediately with no
/// mutual exclusion — models the degraded no-<c>navigator.locks</c> path (and
/// the pre-mutex behavior), so single-tab tests keep exercising exactly the
/// pre-mutex semantics.</item>
/// <item><b><see cref="Mode.Serializing"/></b>: one <c>SemaphoreSlim(1,1)</c>
/// shared by every manager handed the same instance — models what
/// <c>navigator.locks</c> enforces across tabs, so cross-tab race tests can pin
/// the serialized renewal deterministically without a browser.</item>
/// </list>
/// No work is ever re-run or dropped: the fake is only about ordering.
/// </summary>
public sealed class FakeCrossTabLock : ICrossTabLockService
{
    public enum Mode
    {
        Inline,
        Serializing
    }

    private readonly SemaphoreSlim _mutex = new(1, 1);

    public FakeCrossTabLock(Mode mode = Mode.Inline)
    {
        LockMode = mode;
    }

    public Mode LockMode { get; }

    public async Task<T> ExecuteWithLockAsync<T>(string name, Func<Task<T>> work)
    {
        if (LockMode == Mode.Inline)
            return await work();

        await _mutex.WaitAsync();
        try
        {
            return await work();
        }
        finally
        {
            _mutex.Release();
        }
    }
}
