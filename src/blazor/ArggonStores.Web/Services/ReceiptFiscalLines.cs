using ArggonStores.Shared.Store;

namespace ArggonStores.Web.Services;

/// <summary>
/// Thermal-print mirror of the API's ReceiptIssuerLines: the store's fiscal identity
/// lines (only those that are set) and the non-fiscal legend. Phone and address are
/// printed separately by receipt-print.js.
/// </summary>
public static class ReceiptFiscalLines
{
    public const string NonFiscalLegend = "DOCUMENTO NO VÁLIDO COMO FACTURA";

    public static IReadOnlyList<string> Build(StoreDto store)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(store.LegalName) && store.LegalName != store.Name)
            lines.Add(store.LegalName);
        if (store.Cuit is { Length: 11 } c)
            lines.Add($"CUIT: {c[..2]}-{c[2..10]}-{c[10]}");
        if (!string.IsNullOrWhiteSpace(store.GrossIncomeNumber))
            lines.Add($"Ing. Brutos: {store.GrossIncomeNumber}");
        if (IvaConditions.LabelFor(store.IvaCondition) is { } iva)
            lines.Add(iva);
        if (store.ActivityStartDate is { } start)
            lines.Add($"Inicio de actividades: {start.ToString("dd'/'MM'/'yyyy", System.Globalization.CultureInfo.InvariantCulture)}");
        return lines;
    }
}
