namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Thin ACS transport seam so <see cref="AcsEmailSender"/> can be unit-tested without
/// Azure SDK types crossing into Application. Infrastructure-only.
/// </summary>
public interface IAcsEmailTransport
{
    /// <summary>
    /// Starts a send and polls the long-running operation at most once.
    /// Maps ACS outcomes to a transport result; never re-sends.
    /// </summary>
    Task<AcsTransportResult> SendOnceAsync(
        AcsTransportRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Re-polls a prior operation id without starting a new send (Reviewer M1 reconcile).
    /// </summary>
    Task<AcsTransportResult> GetOperationStatusAsync(
        string operationId,
        CancellationToken cancellationToken);
}

public sealed class AcsTransportRequest
{
    public required string SenderAddress { get; init; }
    public required string RecipientAddress { get; init; }
    public required string Subject { get; init; }
    public required string HtmlBody { get; init; }
    public string? TextBody { get; init; }
    public string? IdempotencyKey { get; init; }
}

public abstract record AcsTransportResult
{
    public sealed record Succeeded(string OperationId) : AcsTransportResult;
    public sealed record Failed(string ErrorCode, bool Retryable) : AcsTransportResult;
    public sealed record Ambiguous(string? OperationId, string Reason) : AcsTransportResult;
}
