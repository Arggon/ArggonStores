namespace ArggonStores.Application.Billing.Monotributo;

public readonly record struct MonotributoRollingIngresoSnapshot(
    decimal RollingIngresoBrutoArs,
    DateOnly? FirstAuthorizedCbteFchArt,
    bool IssuerFound = true);

/// <summary>
/// Sums authorized Factura C ImpTotal (− linked NC C) by <c>CbteFch</c> in an ART window.
/// Issued/CAE only — never MP settlements or MRR (Finance #974).
/// </summary>
public interface IMonotributoRollingIngresoQuery
{
    Task<MonotributoRollingIngresoSnapshot> GetSnapshotAsync(
        DateOnly fromInclusiveArt,
        DateOnly toInclusiveArt,
        CancellationToken cancellationToken = default);
}
