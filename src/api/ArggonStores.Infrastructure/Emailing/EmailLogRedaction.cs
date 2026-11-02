namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Redacts PII before email envelope fields hit logs. Recipients become
/// <c>j***@d***.com</c>-style masks; subjects are never logged — use
/// <see cref="MessageTypeOrUnspecified"/> instead.
/// </summary>
public static class EmailLogRedaction
{
    public const string UnspecifiedMessageType = "unspecified";

    /// <summary>
    /// Masks an email as <c>{first}***@{first}***{rest-of-domain}</c>, e.g.
    /// <c>john@domain.com</c> → <c>j***@d***.com</c>.
    /// </summary>
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "***";
        }

        var at = email.IndexOf('@');
        if (at <= 0 || at >= email.Length - 1)
        {
            return "***";
        }

        var local = email[..at];
        var domain = email[(at + 1)..];
        var localMask = local[0] + "***";

        var dot = domain.IndexOf('.');
        if (dot <= 0)
        {
            return $"{localMask}@***";
        }

        var domainMask = domain[0] + "***" + domain[dot..];
        return $"{localMask}@{domainMask}";
    }

    /// <summary>Non-PII message-type id for logs; never the Subject line.</summary>
    public static string MessageTypeOrUnspecified(string? messageType) =>
        string.IsNullOrWhiteSpace(messageType) ? UnspecifiedMessageType : messageType.Trim();
}
