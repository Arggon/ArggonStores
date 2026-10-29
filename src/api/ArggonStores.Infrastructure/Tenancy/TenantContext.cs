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

    public void RunAs(Guid storeId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (storeId == Guid.Empty)
        {
            throw new ArgumentException("Store id must be a non-empty Guid.", nameof(storeId));
        }

        _storeId = storeId;
        _isPlatform = false;
        _logger.LogInformation(
            "AUDIT tenant-run-as: store {StoreId} reason {Reason}",
            storeId,
            reason);
    }

    public void RunAsPlatform(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        _storeId = null;
        _isPlatform = true;
        _logger.LogInformation(
            "AUDIT tenant-run-as-platform: reason {Reason}",
            reason);
    }
}
