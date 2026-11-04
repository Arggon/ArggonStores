using ArggonStores.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// ACS-backed <see cref="IEmailSender"/>. Selected when <c>Email:Provider=Acs</c>.
/// Retries only on 429/5xx for the initial send; never re-sends on an ambiguous result.
/// Azure SDK types do not cross this adapter.
/// </summary>
public sealed class AcsEmailSender : IEmailSender
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan[] Backoffs =
    [
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(2000),
    ];

    private readonly EmailOptions _options;
    private readonly IAcsEmailTransport _transport;
    private readonly ILogger<AcsEmailSender> _logger;

    public AcsEmailSender(
        IOptions<EmailOptions> options,
        IAcsEmailTransport transport,
        ILogger<AcsEmailSender> logger)
    {
        _options = options.Value;
        _transport = transport;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var fromAddress = string.IsNullOrWhiteSpace(message.FromOverride)
            ? _options.FromAddress
            : message.FromOverride;

        var request = new AcsTransportRequest
        {
            SenderAddress = fromAddress,
            RecipientAddress = message.To,
            Subject = message.Subject,
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody,
            IdempotencyKey = message.IdempotencyKey,
        };

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await _transport.SendOnceAsync(request, cancellationToken).ConfigureAwait(false);

            switch (result)
            {
                case AcsTransportResult.Succeeded ok:
                    _logger.LogInformation(
                        "ACS email accepted To={To} MessageType={MessageType} OperationIdLen={OpLen}",
                        EmailLogRedaction.MaskEmail(message.To),
                        EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType),
                        ok.OperationId.Length);
                    return EmailSendResult.Ok(ok.OperationId);

                case AcsTransportResult.Failed fail when fail.Retryable && attempt < MaxAttempts - 1:
                    _logger.LogWarning(
                        "ACS email retryable failure attempt={Attempt} code={Code} To={To} MessageType={MessageType}",
                        attempt + 1,
                        fail.ErrorCode,
                        EmailLogRedaction.MaskEmail(message.To),
                        EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType));
                    await Task.Delay(Backoffs[attempt], cancellationToken).ConfigureAwait(false);
                    continue;

                case AcsTransportResult.Failed fail:
                    _logger.LogError(
                        "ACS email failed code={Code} To={To} MessageType={MessageType}",
                        fail.ErrorCode,
                        EmailLogRedaction.MaskEmail(message.To),
                        EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType));
                    return EmailSendResult.Fail("ACS send failed.");

                case AcsTransportResult.Ambiguous amb:
                    _logger.LogError(
                        "ACS email ambiguous reason={Reason} To={To} MessageType={MessageType} OperationIdLen={OpLen}",
                        amb.Reason,
                        EmailLogRedaction.MaskEmail(message.To),
                        EmailLogRedaction.MessageTypeOrUnspecified(message.MessageType),
                        amb.OperationId?.Length ?? 0);
                    return EmailSendResult.Unknown(amb.OperationId, "ACS send ambiguous.");

                default:
                    return EmailSendResult.Unknown(error: "ACS send unknown result.");
            }
        }

        return EmailSendResult.Fail("ACS send failed after retries.");
    }
}
