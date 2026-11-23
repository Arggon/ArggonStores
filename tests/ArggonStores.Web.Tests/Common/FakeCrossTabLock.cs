using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Common;
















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
