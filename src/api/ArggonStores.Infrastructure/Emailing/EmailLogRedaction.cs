using ArggonStores.Application.Email;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Redacts PII before email envelope fields hit logs. Recipients become
/// <c>j***@d***.com</c>-style masks; subjects are never logged — use
/// <see cref="MessageTypeOrUnspecified"/> instead.
/// </summary>
public static class EmailLogRedaction
{
    public const string UnspecifiedMessageType = "unspecified";

    /// <inheritdoc cref="EmailAddressMasking.Mask"/>
    public static string MaskEmail(string? email) => EmailAddressMasking.Mask(email);

    /// <summary>Non-PII message-type id for logs; never the Subject line.</summary>
    public static string MessageTypeOrUnspecified(string? messageType) =>
        string.IsNullOrWhiteSpace(messageType) ? UnspecifiedMessageType : messageType.Trim();
}
