using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Testing DI default for <see cref="ITenantContext"/>: start in
/// <c>RunAsPlatform("testing-integration-default")</c> for the lifetime of the
/// scope. Production <see cref="TenantContext"/> starts unset (fail-closed).
/// Integration tests seed/verify <c>ITenantScoped</c> rows without HTTP middleware,
/// and many anonymous HTTP paths still touch filtered sets; the Testing default
/// keeps those paths working. Middleware still nests <c>RunAs(storeId)</c> for
/// JWT / storefront; dispose restores platform, then this type's dispose restores unset.
/// </summary>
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
