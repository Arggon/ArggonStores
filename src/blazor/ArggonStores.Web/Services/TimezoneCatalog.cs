namespace ArggonStores.Web.Services;

/// <summary>
/// Curated list of common IANA timezones offered in the store settings selector,
/// LatAm zones first (spec display-sales-in-user-timezone, task 6.1). Only IANA
/// identifiers are stored (design D3).
/// </summary>
public static class TimezoneCatalog
{
    public sealed record Option(string Id, string Label);

    public static readonly IReadOnlyList<Option> Options = new[]
    {
        new Option("America/Argentina/Buenos_Aires", "Argentina — Buenos Aires"),
        new Option("America/Argentina/Cordoba", "Argentina — Córdoba"),
        new Option("America/Argentina/Mendoza", "Argentina — Mendoza"),
        new Option("America/Santiago", "Chile — Santiago"),
        new Option("America/Sao_Paulo", "Brasil — São Paulo"),
        new Option("America/Lima", "Perú — Lima"),
        new Option("America/Bogota", "Colombia — Bogotá"),
        new Option("America/Mexico_City", "México — Ciudad de México"),
        new Option("America/Montevideo", "Uruguay — Montevideo"),
        new Option("America/Asuncion", "Paraguay — Asunción"),
        new Option("America/Caracas", "Venezuela — Caracas"),
        new Option("America/La_Paz", "Bolivia — La Paz"),
        new Option("America/Quito", "Ecuador — Quito"),
        new Option("America/Guatemala", "Guatemala"),
        new Option("America/Costa_Rica", "Costa Rica"),
        new Option("America/Panama", "Panamá"),
        new Option("America/Havana", "Cuba — La Habana"),
        new Option("America/Santo_Domingo", "Rep. Dominicana — Santo Domingo"),
        new Option("America/Tegucigalpa", "Honduras — Tegucigalpa"),
        new Option("America/Managua", "Nicaragua — Managua"),
        new Option("America/San_Salvador", "El Salvador — San Salvador"),
        new Option("UTC", "UTC"),
        new Option("Europe/Madrid", "España — Madrid"),
        new Option("Europe/Lisbon", "Portugal — Lisboa"),
        new Option("Europe/London", "Reino Unido — Londres"),
        new Option("Europe/Paris", "Francia — París"),
        new Option("Europe/Berlin", "Alemania — Berlín"),
        new Option("Europe/Rome", "Italia — Roma"),
        new Option("America/New_York", "EE. UU. — Nueva York"),
        new Option("America/Chicago", "EE. UU. — Chicago"),
        new Option("America/Denver", "EE. UU. — Denver"),
        new Option("America/Phoenix", "EE. UU. — Phoenix"),
        new Option("America/Los_Angeles", "EE. UU. — Los Ángeles"),
        new Option("America/Toronto", "Canadá — Toronto"),
        new Option("America/Vancouver", "Canadá — Vancouver"),
        new Option("Asia/Tokyo", "Japón — Tokio"),
        new Option("Asia/Shanghai", "China — Shanghái"),
        new Option("Australia/Sydney", "Australia — Sídney")
    };

    public static bool ContainsId(string? ianaId)
        => !string.IsNullOrWhiteSpace(ianaId) && Options.Any(o => o.Id == ianaId);
}
