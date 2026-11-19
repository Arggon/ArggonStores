using System.Net;
using System.Net.Mail;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>Default factory that wraps <see cref="SmtpClient"/>.</summary>
public sealed class SystemNetSmtpClientFactory : ISmtpClientFactory
{
    public ISmtpClient Create(SmtpEmailOptions smtp)
    {
        ArgumentNullException.ThrowIfNull(smtp);
        return new SystemNetSmtpClient(smtp);
    }
}

internal sealed class SystemNetSmtpClient : ISmtpClient
{
    private readonly SmtpClient _client;

    public SystemNetSmtpClient(SmtpEmailOptions smtp)
    {
        var timeoutMs = checked(smtp.TimeoutSeconds * 1000);
        _client = new SmtpClient(smtp.Host, smtp.Port)
        {
            EnableSsl = smtp.UseStartTls,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = timeoutMs,
        };

        if (!string.IsNullOrWhiteSpace(smtp.Username))
        {
            _client.Credentials = new NetworkCredential(smtp.Username, smtp.Password ?? string.Empty);
        }
    }

    public Task SendMailAsync(MailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        return _client.SendMailAsync(message).WaitAsync(cancellationToken);
    }

    public void Dispose() => _client.Dispose();
}
