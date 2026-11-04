using System.Security.Cryptography;
using System.Text;
using Azure;
using Azure.Core;
using Azure.Communication.Email;
using Azure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// ACS Email transport: <see cref="EmailClient"/> + managed identity.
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

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("Email:Acs:Endpoint must be an absolute https URI.");

        // Prefer user-assigned MI via AZURE_CLIENT_ID (ACA); fall back to default chain only when unset.
        var clientId = Environment.GetEnvironmentVariable("AZURE_CLIENT_ID");
        TokenCredential credential = string.IsNullOrWhiteSpace(clientId)
            ? new DefaultAzureCredential()
            : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));
        return new EmailClient(uri, credential);
    }

    public async Task<AcsTransportResult> SendOnceAsync(
        AcsTransportRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Architect M4 / Security: fail closed — never mint a random Repeatability-Request-ID.
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            return new AcsTransportResult.Failed("missing-idempotency-key", Retryable: false);

        var content = new EmailContent(request.Subject)
        {
            Html = request.HtmlBody,
            PlainText = request.TextBody,
        };
        var message = new global::Azure.Communication.Email.EmailMessage(
            senderAddress: request.SenderAddress,
            recipientAddress: request.RecipientAddress,
            content: content);

        var operationId = ToStableGuid(request.IdempotencyKey);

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
            _logger.LogWarning(
                "ACS send start retryable type={ExType} code={Code} status={Status}",
                ex.GetType().Name,
                ex.ErrorCode ?? $"http-{ex.Status}",
                ex.Status);
            return new AcsTransportResult.Failed(ex.ErrorCode ?? $"http-{ex.Status}", Retryable: true);
        }
        catch (RequestFailedException ex)
        {
            _logger.LogWarning(
                "ACS send start failed type={ExType} code={Code} status={Status}",
                ex.GetType().Name,
                ex.ErrorCode ?? $"http-{ex.Status}",
                ex.Status);
            return new AcsTransportResult.Failed(ex.ErrorCode ?? $"http-{ex.Status}", Retryable: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Legal / Security: log type + code only — never full exception (may contain PII).
            _logger.LogWarning(
                "ACS send start failed type={ExType} code={Code}",
                ex.GetType().Name,
                "start-failed");
            return new AcsTransportResult.Ambiguous(null, "start-failed");
        }

        return await MapOperationAsync(operation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AcsTransportResult> GetOperationStatusAsync(
        string operationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(operationId))
            return new AcsTransportResult.Failed("missing-operation-id", Retryable: false);

        try
        {
            // Re-attach to the LRO by id — do not start a new send.
            var operation = new EmailSendOperation(operationId, _client.Value);
            return await MapOperationAsync(operation, cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (IsRetryable(ex))
        {
            return new AcsTransportResult.Ambiguous(operationId, ex.ErrorCode ?? "poll-retryable");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                "ACS poll failed type={ExType} code={Code}",
                ex.GetType().Name,
                "poll-failed");
            return new AcsTransportResult.Ambiguous(operationId, "poll-failed");
        }
    }

    private async Task<AcsTransportResult> MapOperationAsync(
        EmailSendOperation operation,
        CancellationToken cancellationToken)
    {
        var opId = operation.Id;
        try
        {
            await operation.UpdateStatusAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (IsRetryable(ex))
        {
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
