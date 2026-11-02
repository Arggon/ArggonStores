namespace ArggonStores.Application.Export;

/// <summary>Process-wide cap on simultaneous merchant data exports.</summary>
public interface IMerchantDataExportConcurrencyGate
{
    /// <summary>Try to enter. On success, dispose the lease to release the slot.</summary>
    bool TryEnter(out IDisposable? lease);
}

public sealed class MerchantDataExportConcurrencyGate : IMerchantDataExportConcurrencyGate
{
    private readonly SemaphoreSlim _semaphore;

    public MerchantDataExportConcurrencyGate(Microsoft.Extensions.Options.IOptions<MerchantDataExportOptions> options)
    {
        var n = Math.Max(1, options.Value.MaxConcurrentExports);
        _semaphore = new SemaphoreSlim(n, n);
    }

    /// <summary>Test helper: fixed capacity.</summary>
    internal MerchantDataExportConcurrencyGate(int maxConcurrent)
    {
        var n = Math.Max(1, maxConcurrent);
        _semaphore = new SemaphoreSlim(n, n);
    }

    public bool TryEnter(out IDisposable? lease)
    {
        if (!_semaphore.Wait(0))
        {
            lease = null;
            return false;
        }

        lease = new Releaser(_semaphore);
        return true;
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private SemaphoreSlim? _semaphore = semaphore;

        public void Dispose()
        {
            var s = Interlocked.Exchange(ref _semaphore, null);
            s?.Release();
        }
    }
}
