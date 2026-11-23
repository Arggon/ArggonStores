namespace ArggonStores.Application.Billing.Invoicing;





public interface IPlatformFiscalIssuerResolver
{
    Task<PlatformFiscalIssuerSnapshot?> GetActiveAsync(
        PlatformFiscalEnvironment environment,
        CancellationToken cancellationToken = default);
}
