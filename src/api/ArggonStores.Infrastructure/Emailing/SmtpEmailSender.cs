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
    ISmtpClientFactory smtpClientFactory,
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
            using var mail = BuildMailMessage(message, fromAddress, opts.FromDisplayName);

            using var client = smtpClientFactory.Create(opts.Smtp);

            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);

            logger.LogInformation(
                "SMTP email accepted for To={To} MessageType={MessageType}",
                EmailLogRedaction.MaskEmail(message.To),
                EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType));
            return EmailSendResult.Ok();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "SMTP email failed for To={To} MessageType={MessageType}",
                EmailLogRedaction.MaskEmail(message.To),
                EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType));
            // Do not surface relay exception text to callers (may include host/auth detail).
            return EmailSendResult.Fail("SMTP send failed.");
        }
    }

    /// <summary>
    /// When both HTML and text are present, emit both as AlternateViews
    /// (text/plain + text/html). Setting Body + IsBodyHtml and then adding only a
    /// text/plain AlternateView collapses the HTML part to text/plain in System.Net.Mail.
    /// </summary>
    internal static MailMessage BuildMailMessage(EmailMessage message, string fromAddress, string? fromDisplayName)
    {
        var mail = new MailMessage
        {
            From = string.IsNullOrWhiteSpace(fromDisplayName)
                ? new MailAddress(fromAddress)
                : new MailAddress(fromAddress, fromDisplayName),
            Subject = message.Subject,
        };
        mail.To.Add(new MailAddress(message.To));

        var hasHtml = !string.IsNullOrWhiteSpace(message.HtmlBody);
        var hasText = !string.IsNullOrWhiteSpace(message.TextBody);

        if (hasHtml && hasText)
        {
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                message.TextBody!,
                null,
                "text/plain"));
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                message.HtmlBody,
                null,
                "text/html"));
        }
        else if (hasHtml)
        {
            mail.Body = message.HtmlBody;
            mail.IsBodyHtml = true;
        }
        else if (hasText)
        {
            mail.Body = message.TextBody;
            mail.IsBodyHtml = false;
        }
        else
        {
            mail.Body = string.Empty;
        }

        return mail;
    }
}
