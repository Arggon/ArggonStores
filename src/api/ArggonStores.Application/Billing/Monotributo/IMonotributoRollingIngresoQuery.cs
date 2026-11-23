namespace ArggonStores.Application.Billing.Monotributo;

public readonly record struct MonotributoRollingIngresoSnapshot(
    decimal RollingIngresoBrutoArs,
    DateOnly? FirstAuthorizedCbteFchArt,
    bool IssuerFound = true);





public interface IMonotributoRollingIngresoQuery
{
    Task<MonotributoRollingIngresoSnapshot> GetSnapshotAsync(
        DateOnly fromInclusiveArt,
        DateOnly toInclusiveArt,
        CancellationToken cancellationToken = default);
}
