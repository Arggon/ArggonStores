namespace ArggonStores.Application.Email;

/// <summary>
/// #1005 transactional email port. Production implementations are selected by
/// <c>Email:Provider</c> (default <c>Off</c> → no-op so CI and local never send).
/// </summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
