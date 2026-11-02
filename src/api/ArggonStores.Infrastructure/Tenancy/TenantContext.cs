using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Infrastructure.Tenancy;

/// <summary>Scoped mutable <see cref="ITenantContext"/> (ADR-0008 / #1006 S1).</summary>
public sealed class TenantContext : ITenantContext
{
    private readonly ILogger<TenantContext> _logger;
    private Guid? _storeId;
    private bool _isPlatform;

    public TenantContext(ILogger<TenantContext> logger)
    {
        _logger = logger;
    }

    public bool HasStore => _storeId is not null;

    public bool IsPlatform => _isPlatform;

    public Guid StoreId =>
        _storeId ?? throw new InvalidOperationException(
            "No store tenant is set on ITenantContext. Call RunAs(storeId, reason) for a store scope, or RunAsPlatform(reason) for a platform-wide scope (StoreId remains unreadable in platform mode).");

    public IDisposable RunAs(Guid storeId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("Store id must be a non-empty Guid.", nameof(storeId));
        }

        if (_storeId is Guid current && current != storeId)
        {
            throw new InvalidOperationException(
                $"Cannot switch ITenantContext from store {current} to {storeId}. Nested RunAs is only allowed for the same store; use a disposable RunAsPlatform scope for cross-store work.");
        }

        var previousStoreId = _storeId;
        var previousIsPlatform = _isPlatform;

        _storeId = storeId;
        _isPlatform = false;
        // Request JWT / subdomain paths: Debug. Platform elevation stays Information.
        _logger.LogDebug(
            "AUDIT tenant-run-as: store {StoreId} reason {Reason}",
            storeId,
            reason);

        return new TenantOverride(this, previousStoreId, previousIsPlatform);
    }

    public IDisposable RunAsPlatform(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        var previousStoreId = _storeId;
        var previousIsPlatform = _isPlatform;

        _storeId = null;
        _isPlatform = true;
        _logger.LogInformation(
            "AUDIT tenant-run-as-platform: reason {Reason}",
            reason);

        return new TenantOverride(this, previousStoreId, previousIsPlatform);
    }

    private void Restore(Guid? storeId, bool isPlatform)
    {
        _storeId = storeId;
        _isPlatform = isPlatform;
    }

    private sealed class TenantOverride : IDisposable
    {
        private readonly TenantContext _owner;
        private readonly Guid? _previousStoreId;
        private readonly bool _previousIsPlatform;
        private bool _disposed;

        public TenantOverride(TenantContext owner, Guid? previousStoreId, bool previousIsPlatform)
        {
            _owner = owner;
            _previousStoreId = previousStoreId;
            _previousIsPlatform = previousIsPlatform;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _owner.Restore(_previousStoreId, _previousIsPlatform);
        }
    }
}
