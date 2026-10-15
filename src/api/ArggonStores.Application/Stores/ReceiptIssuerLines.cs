using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Application.Stores;

/// <summary>
/// Issuer header lines for the POS receipt (pure, so the receipt copy is unit-testable
/// without rendering a PDF). Follows the issuer data RG 1415 Anexo II lists for
/// comprobantes (razón social, domicilio, CUIT, Ingresos Brutos, condición frente al IVA,
/// inicio de actividades). Lines are printed only for the data the store has set; no
/// value is invented. The ticket itself is non-fiscal, hence <see cref="NonFiscalLegend"/>.
/// </summary>
public static class ReceiptIssuerLines
{
    /// <summary>
    /// Printed on every receipt: this ticket is not the fiscal comprobante (factura
    /// electrónica with CAE or controlador fiscal), which the store must issue separately.
    /// </summary>
    public const string NonFiscalLegend = "DOCUMENTO NO VÁLIDO COMO FACTURA";

    public static IReadOnlyList<string> Build(Store store)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(store.LegalName) && store.LegalName != store.Name)
            lines.Add(store.LegalName);
        if (!string.IsNullOrWhiteSpace(store.Address))
            lines.Add(store.Address);
        if (!string.IsNullOrWhiteSpace(store.Phone))
            lines.Add($"Tel: {store.Phone}");
        if (!string.IsNullOrWhiteSpace(store.Cuit))
            lines.Add($"CUIT: {Cuit.Format(store.Cuit)}");
        if (!string.IsNullOrWhiteSpace(store.GrossIncomeNumber))
            lines.Add($"Ing. Brutos: {store.GrossIncomeNumber}");
        if (store.IvaCondition is { } iva)
            lines.Add(IvaLegend(iva));
        if (store.ActivityStartDate is { } start)
            lines.Add($"Inicio de actividades: {start.ToString("dd'/'MM'/'yyyy", System.Globalization.CultureInfo.InvariantCulture)}");
        return lines;
    }

    public static string IvaLegend(IvaCondition condition) => condition switch
    {
        IvaCondition.ResponsableInscripto => "IVA Responsable Inscripto",
        IvaCondition.Exento => "IVA Exento",
        IvaCondition.Monotributo => "Responsable Monotributo",
        IvaCondition.NoResponsable => "No Responsable IVA",
        _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, null)
    };
}
