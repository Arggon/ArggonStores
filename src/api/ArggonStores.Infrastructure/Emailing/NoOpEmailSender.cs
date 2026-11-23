using ArggonStores.Application.Email;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Infrastructure.Emailing;






public sealed class NoOpEmailSender(ILogger<NoOpEmailSender> logger) : IEmailSender
{
    public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        logger.LogDebug(
            "Email Provider=Off: suppressed send To={To} MessageType={MessageType}",
            EmailLogRedaction.MaskEmail(message.To),
            EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType));
        return Task.FromResult(EmailSendResult.Fail("provider-off"));
    }
}
