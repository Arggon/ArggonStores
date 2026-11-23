using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Common;










internal sealed class TestingDefaultPlatformTenantContext : ITenantContext, IDisposable
{
    private readonly TenantContext _inner;
    private readonly IDisposable _rootPlatform;
    private bool _disposed;

    public TestingDefaultPlatformTenantContext(ILogger<TenantContext> logger)
    {
        _inner = new TenantContext(logger);
        _rootPlatform = _inner.RunAsPlatform("testing-integration-default");
    }

    public bool HasStore => _inner.HasStore;

    public bool IsPlatform => _inner.IsPlatform;

    public Guid StoreId => _inner.StoreId;

    public IDisposable RunAs(Guid storeId, string reason) => _inner.RunAs(storeId, reason);

    public IDisposable RunAsPlatform(string reason) => _inner.RunAsPlatform(reason);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _rootPlatform.Dispose();
    }
}
