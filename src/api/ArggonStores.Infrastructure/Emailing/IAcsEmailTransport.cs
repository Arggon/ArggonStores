namespace ArggonStores.Infrastructure.Emailing;





public interface IAcsEmailTransport
{




    Task<AcsTransportResult> SendOnceAsync(
        AcsTransportRequest request,
        CancellationToken cancellationToken);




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
