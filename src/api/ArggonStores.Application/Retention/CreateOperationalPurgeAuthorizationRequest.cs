using ArggonStores.Application.PlatformAdmin;

namespace ArggonStores.Application.Retention;


public sealed class CreateOperationalPurgeAuthorizationRequest
{

    public string Reason { get; init; } = string.Empty;
}


public sealed class OperationalPurgeAuthorizationDto
{
    public Guid Id { get; init; }
    public Guid StoreId { get; init; }
    public Guid ApprovedBy { get; init; }
    public DateTime ApprovedAt { get; init; }
    public DateTime ExpiresAt { get; init; }
    public Guid AuditId { get; init; }
}

public interface IOperationalPurgeAuthorizationService
{





    Task<OperationalPurgeAuthorizationDto?> CreateAsync(
        Guid storeId,
        CreateOperationalPurgeAuthorizationRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default);
}
