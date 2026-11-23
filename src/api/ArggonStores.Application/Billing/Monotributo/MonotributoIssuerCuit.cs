using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Application.Billing.Monotributo;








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
