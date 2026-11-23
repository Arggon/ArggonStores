using System.Text;
using ArggonStores.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;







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
            "Email Provider=Log: sink To={To} From={From} MessageType={MessageType} HtmlBytes={HtmlBytes} TextBytes={TextBytes}",
            EmailLogRedaction.MaskEmail(message.To),
            EmailLogRedaction.MaskEmail(from),
            EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType),
            htmlBytes,
            textBytes);

        return Task.FromResult(EmailSendResult.Fail("provider-log"));
    }
}
