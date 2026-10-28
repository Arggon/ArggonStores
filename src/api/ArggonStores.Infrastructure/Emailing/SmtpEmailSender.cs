using System.Net;
using System.Net.Mail;
using ArggonStores.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// SMTP-backed <see cref="IEmailSender"/>. Works with any SMTP relay that accepts
/// STARTTLS/login (SendGrid smtp.sendgrid.net, SES, Brevo, etc.). Credentials come
/// from <see cref="EmailOptions.Smtp"/> (env / Key Vault).
/// </summary>
public sealed class SmtpEmailSender(
    IOptions<EmailOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var opts = options.Value;
        var fromAddress = string.IsNullOrWhiteSpace(message.FromOverride)
            ? opts.FromAddress
            : message.FromOverride;

        try
        {
            using var mail = new MailMessage
            {
                From = string.IsNullOrWhiteSpace(opts.FromDisplayName)
                    ? new MailAddress(fromAddress)
                    : new MailAddress(fromAddress, opts.FromDisplayName),
                Subject = message.Subject,
                Body = message.HtmlBody,
                IsBodyHtml = true,
            };
            mail.To.Add(new MailAddress(message.To));
            if (!string.IsNullOrWhiteSpace(message.TextBody))
            {
                var plain = AlternateView.CreateAlternateViewFromString(
                    message.TextBody,
                    null,
                    "text/plain");
                mail.AlternateViews.Add(plain);
            }

            using var client = new SmtpClient(opts.Smtp.Host, opts.Smtp.Port)
            {
                EnableSsl = opts.Smtp.UseStartTls,
                DeliveryMethod = SmtpDeliveryMethod.Network,
            };

            if (!string.IsNullOrWhiteSpace(opts.Smtp.Username))
            {
                client.Credentials = new NetworkCredential(opts.Smtp.Username, opts.Smtp.Password ?? string.Empty);
            }

            // SmtpClient has no native CancellationToken; honor cancel before the blocking send.
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMailAsync(mail).WaitAsync(cancellationToken).ConfigureAwait(false);

            logger.LogInformation("SMTP email accepted for To={To} Subject={Subject}", message.To, message.Subject);
            return EmailSendResult.Ok();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "SMTP email failed for To={To} Subject={Subject}", message.To, message.Subject);
            return EmailSendResult.Fail(ex.Message);
        }
    }
}
