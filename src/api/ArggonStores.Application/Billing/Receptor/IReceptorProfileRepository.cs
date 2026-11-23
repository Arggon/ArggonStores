namespace ArggonStores.Application.Billing.Receptor;






public interface IReceptorProfileRepository
{
    Task<ReceptorProfileSnapshot?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);





    Task<int?> TrySaveAsync(
        Guid storeId,
        int expectedVersion,
        ReceptorProfileWrite write,
        DateTime utcNow,
        CancellationToken cancellationToken = default);


    Task<bool> HasPendingReceptorFailureAsync(Guid storeId, CancellationToken cancellationToken = default);


    Task<IReadOnlyList<ReceptorRequeueCandidate>> ListRequeueCandidatesAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);







    Task<bool> TryPromoteAsync(
        Guid storeId,
        Guid hookId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);






    Task<bool> TryFlagManualReviewAsync(
        Guid storeId,
        Guid hookId,
        string manualReviewCode,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}


public sealed record ReceptorProfileSnapshot(
    string? ConditionKey,
    int? CondicionIvaId,
    int? DocTipo,
    string? DocNro,
    string? Name,
    int Version,
    string? TicketCuit,
    string? TicketIvaCondition,
    string? TicketLegalName);

public sealed record ReceptorProfileWrite(
    string ConditionKey,
    int CondicionIvaId,
    int DocTipo,
    string DocNro,
    string Name);

public sealed record ReceptorRequeueCandidate(Guid HookId, DateTime CreatedAtUtc);
