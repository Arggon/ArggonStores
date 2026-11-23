using System.Net.Mail;

namespace ArggonStores.Infrastructure.Emailing;





public interface ISmtpClient : IDisposable
{
    Task SendMailAsync(MailMessage message, CancellationToken cancellationToken = default);
}

public interface ISmtpClientFactory
{
    ISmtpClient Create(SmtpEmailOptions smtp);
}
