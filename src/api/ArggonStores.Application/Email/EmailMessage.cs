namespace ArggonStores.Application.Email;

/// <summary>
/// Outbound transactional email payload. Templates (trial reminders, purge warning, etc.)
/// render into this shape before <see cref="IEmailSender"/> sends.
/// </summary>
public sealed class EmailMessage
{
    public required string To { get; init; }
    public required string Subject { get; init; }
    public required string HtmlBody { get; init; }
    public string? TextBody { get; init; }
    public string? FromOverride { get; init; }
}
