namespace ArggonStores.Domain.Enums;

/// <summary>
/// The store's "condición frente al IVA", printed on the receipt with the legends
/// RG 1415 Anexo II lists ("IVA Responsable Inscripto", "IVA Exento",
/// "Responsable Monotributo", "No Responsable IVA").
/// </summary>
public enum IvaCondition
{
    ResponsableInscripto,
    Exento,
    Monotributo,
    NoResponsable
}
