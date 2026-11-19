namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Resolves the active <see cref="PlatformFiscalIssuerSnapshot"/> (+ KV cert pin) for the current environment.
/// Platform SaaS path only — never merchant fiscal credentials (ADR-0012).
/// </summary>
public interface IPlatformFiscalIssuerResolver
{
    Task<PlatformFiscalIssuerSnapshot?> GetActiveAsync(
        PlatformFiscalEnvironment environment,
        CancellationToken cancellationToken = default);
}
