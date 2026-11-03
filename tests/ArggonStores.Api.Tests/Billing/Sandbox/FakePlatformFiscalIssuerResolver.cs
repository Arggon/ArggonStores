using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Tests.Billing.Sandbox;

/// <summary>In-memory active-issuer resolver for #974 unit / sandbox tests.</summary>
public sealed class FakePlatformFiscalIssuerResolver : IPlatformFiscalIssuerResolver
{
    private readonly object _gate = new();
    private readonly Dictionary<PlatformFiscalEnvironment, PlatformFiscalIssuerSnapshot> _active = new();

    public void SetActive(PlatformFiscalIssuerSnapshot issuer)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        if (!issuer.IsActive)
            throw new ArgumentException("Issuer must be active.", nameof(issuer));
        lock (_gate)
            _active[issuer.Environment] = issuer;
    }

    public void Clear(PlatformFiscalEnvironment environment)
    {
        lock (_gate)
            _active.Remove(environment);
    }

    public Task<PlatformFiscalIssuerSnapshot?> GetActiveAsync(
        PlatformFiscalEnvironment environment, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(
                _active.TryGetValue(environment, out var snap) ? snap : null);
        }
    }
}
