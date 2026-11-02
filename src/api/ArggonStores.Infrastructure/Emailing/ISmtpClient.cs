using System.Net.Mail;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Thin seam over <see cref="System.Net.Mail.SmtpClient"/> so MIME construction
/// can be unit-tested without a network relay (#1014 Reviewer).
/// </summary>
public interface ISmtpClient : IDisposable
{
    Task SendMailAsync(MailMessage message, CancellationToken cancellationToken = default);
}

public interface ISmtpClientFactory
{
    ISmtpClient Create(SmtpEmailOptions smtp);
}
