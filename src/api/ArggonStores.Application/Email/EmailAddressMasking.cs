namespace ArggonStores.Application.Email;

/// <summary>
/// Masks email addresses for logs and constancia delivery lines (no free-text PII).
/// </summary>
public static class EmailAddressMasking
{
    /// <summary>
    /// Masks an email as <c>{first}***@{first}***{rest-of-domain}</c>, e.g.
    /// <c>john@domain.com</c> → <c>j***@d***.com</c>.
    /// </summary>
    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "***";

        var at = email.IndexOf('@');
        if (at <= 0 || at >= email.Length - 1)
            return "***";

        var local = email[..at];
        var domain = email[(at + 1)..];
        var localMask = local[0] + "***";

        var dot = domain.IndexOf('.');
        if (dot <= 0)
            return $"{localMask}@***";

        var domainMask = domain[0] + "***" + domain[dot..];
        return $"{localMask}@{domainMask}";
    }
}
