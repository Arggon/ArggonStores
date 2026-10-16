namespace ArggonStores.Domain.ValueObjects;

/// <summary>
/// CUIT/CUIL rules: 11 digits where the last one is the mod-11 check digit over the
/// first ten with weights 5,4,3,2,7,6,5,4,3,2 (11 - sum % 11; 11 → 0; 10 → invalid).
/// Accepts the usual "20-12345678-6" dashed form and returns the bare digits.
/// The Web client mirrors this in ArggonStores.Shared.Store.CuitRules.
/// </summary>
public static class Cuit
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

    /// <summary>"20123456786" → "20-12345678-6".</summary>
    public static string Format(string digits)
        => digits.Length == 11 ? $"{digits[..2]}-{digits[2..10]}-{digits[10]}" : digits;
}
