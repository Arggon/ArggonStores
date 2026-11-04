using System.Security.Cryptography;
using System.Text;
using Azure;
using Azure.Communication.Email;
using Azure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// ACS Email transport: <see cref="EmailClient"/> + <see cref="DefaultAzureCredential"/>.
/// No connection string. SDK types stay inside this class.
/// </summary>
public sealed class AzureAcsEmailTransport : IAcsEmailTransport
{
    private readonly IOptions<EmailOptions> _options;
    private readonly ILogger<AzureAcsEmailTransport> _logger;
    private readonly Lazy<EmailClient> _client;

    public AzureAcsEmailTransport(IOptions<EmailOptions> options, ILogger<AzureAcsEmailTransport> logger)
    {
        _options = options;
        _logger = logger;
        _client = new Lazy<EmailClient>(CreateClient);
    }

    /// <summary>Test seam when a pre-built client is injected.</summary>
    internal AzureAcsEmailTransport(EmailClient client, ILogger<AzureAcsEmailTransport> logger)
    {
        _options = Options.Create(new EmailOptions());
        _logger = logger;
        _client = new Lazy<EmailClient>(() => client);
    }

    private EmailClient CreateClient()
    {
        var endpoint = _options.Value.Acs.Endpoint;
        if (string.IsNullOrWhiteSpace(endpoint))
            throw new InvalidOperationException("Email:Acs:Endpoint is required when Provider is Acs.");

        // Managed identity: AZURE_CLIENT_ID selects the user-assigned identity in ACA.
        var credential = new DefaultAzureCredential();
        return new EmailClient(new Uri(endpoint), credential);
    }

    public async Task<AcsTransportResult> SendOnceAsync(
        AcsTransportRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var content = new EmailContent(request.Subject)
        {
            Html = request.HtmlBody,
            PlainText = request.TextBody,
        };
        var message = new global::Azure.Communication.Email.EmailMessage(
            senderAddress: request.SenderAddress,
            recipientAddress: request.RecipientAddress,
            content: content);

        // ACS maps operationId → Repeatability-Request-ID (must be a GUID).
        var operationId = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? Guid.NewGuid()
            : ToStableGuid(request.IdempotencyKey);

        EmailSendOperation operation;
        try
        {
            // Start only — Architect M3: poll once; never re-send on ambiguous.
            operation = await _client.Value.SendAsync(
                WaitUntil.Started,
                message,
                operationId,
                cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (IsRetryable(ex))
        {
            return new AcsTransportResult.Failed(ex.ErrorCode ?? $"http-{ex.Status}", Retryable: true);
        }
        catch (RequestFailedException ex)
        {
            return new AcsTransportResult.Failed(ex.ErrorCode ?? $"http-{ex.Status}", Retryable: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "ACS send start failed with non-RequestFailedException");
            return new AcsTransportResult.Ambiguous(null, "start-failed");
        }

        var opId = operation.Id;
        try
        {
            await operation.UpdateStatusAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (IsRetryable(ex))
        {
            // We already started — do not re-send; treat as ambiguous.
            return new AcsTransportResult.Ambiguous(opId, ex.ErrorCode ?? "poll-retryable");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new AcsTransportResult.Ambiguous(opId, "poll-failed");
        }

        if (!operation.HasCompleted)
            return new AcsTransportResult.Ambiguous(opId, "not-completed");

        if (operation.HasValue
            && operation.Value.Status == EmailSendStatus.Succeeded)
        {
            return new AcsTransportResult.Succeeded(opId);
        }

        if (operation.HasValue
            && operation.Value.Status == EmailSendStatus.Failed)
        {
            return new AcsTransportResult.Failed("acs-failed", Retryable: false);
        }

        // Canceled / Running / unknown → ambiguous; never re-send.
        return new AcsTransportResult.Ambiguous(
            opId,
            operation.HasValue ? operation.Value.Status.ToString() : "no-value");
    }

    private static bool IsRetryable(RequestFailedException ex) =>
        ex.Status == 429 || ex.Status >= 500;

    /// <summary>Stable GUID from the idempotency key (UTF-8 → SHA-256 → first 16 bytes).</summary>
    public static Guid ToStableGuid(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        Span<byte> guidBytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(guidBytes);
        return new Guid(guidBytes);
    }
}
