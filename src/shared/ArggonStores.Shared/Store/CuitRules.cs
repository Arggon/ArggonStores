namespace ArggonStores.Shared.Store;

/// <summary>
/// Client-side mirror of the Domain <c>Cuit</c> rules (11 digits, mod-11 check digit)
/// so the store form can flag a typo before the round trip; the API stays authoritative.
/// </summary>
public static class CuitRules
{
    private static readonly int[] Weights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];

    public static string Normalize(string value)
        => new string(value.Where(c => c != '-' && c != ' ').ToArray());

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var digits = Normalize(value);
        if (digits.Length != 11 || !digits.All(char.IsAsciiDigit)) return false;
        var sum = 0;
        for (var i = 0; i < 10; i++) sum += (digits[i] - '0') * Weights[i];
        var check = 11 - (sum % 11);
        if (check == 11) check = 0;
        if (check == 10) return false;
        return check == digits[10] - '0';
    }
}

/// <summary>Allowed values for <c>IvaCondition</c> on store DTOs, with their Spanish labels.</summary>
public static class IvaConditions
{
    public const string ResponsableInscripto = "ResponsableInscripto";
    public const string Exento = "Exento";
    public const string Monotributo = "Monotributo";
    public const string NoResponsable = "NoResponsable";

    public static readonly IReadOnlyList<(string Value, string Label)> All =
    [
        (ResponsableInscripto, "IVA Responsable Inscripto"),
        (Exento, "IVA Exento"),
        (Monotributo, "Responsable Monotributo"),
        (NoResponsable, "No Responsable IVA"),
    ];

    public static string? LabelFor(string? value)
        => All.FirstOrDefault(c => c.Value == value).Label;
}
