using System.Text;
using ArggonStores.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Dev sink for <c>Email:Provider=Log</c>. Emits an Information log with envelope
/// metadata and body byte lengths (not body content) so local callers can verify the
/// pipeline without a relay. Do not use in Production — see
/// <see cref="EmailProviderOffWarningService"/>.
/// </summary>
public sealed class LoggingEmailSender(
    IOptions<EmailOptions> options,
    ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var opts = options.Value;
        var from = string.IsNullOrWhiteSpace(message.FromOverride) ? opts.FromAddress : message.FromOverride!;
        var htmlBytes = Encoding.UTF8.GetByteCount(message.HtmlBody ?? string.Empty);
        var textBytes = message.TextBody is null ? 0 : Encoding.UTF8.GetByteCount(message.TextBody);

        logger.LogInformation(
            "Email Provider=Log: sink To={To} From={From} Subject={Subject} HtmlBytes={HtmlBytes} TextBytes={TextBytes}",
            message.To,
            from,
            message.Subject,
            htmlBytes,
            textBytes);

        return Task.FromResult(EmailSendResult.Ok(providerMessageId: "log"));
    }
}
