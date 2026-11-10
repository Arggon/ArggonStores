using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Normalizes <c>Billing:MonotributoIssuerCuit</c> the same way as
/// <see cref="Cuit.Normalize"/> (strips dashes and spaces) and then requires
/// exactly 11 ASCII digits. The tripwire does not require the mod-11 check
/// digit: a typo still filters to that exact 11-digit value (or skips when
/// the value is not 11 digits).
/// </summary>
public static class MonotributoIssuerCuit
{
    public static bool TryNormalize(string? value, out string digits)
    {
        digits = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = Cuit.Normalize(value);
        if (normalized.Length != 11 || !normalized.All(char.IsAsciiDigit))
            return false;

        digits = normalized;
        return true;
    }
}
