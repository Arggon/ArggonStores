using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Application.Stores;








public static class ReceiptIssuerLines
{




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
