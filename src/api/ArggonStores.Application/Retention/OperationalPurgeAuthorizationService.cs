using System.Text.Json;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Retention;

/// <summary>
/// #1003b-auth / F20 — PlatformAdmin mint of <see cref="OperationalPurgeAuthorization"/>.
/// Always under <c>RunAs(storeId)</c>; never <c>RunAsPlatform</c> / <c>IgnoreQueryFilters</c>.
/// </summary>
public sealed class OperationalPurgeAuthorizationService : IOperationalPurgeAuthorizationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly ITenantContext _tenant;
    private readonly IOperationalPurgeRepository _purgeRepository;
    private readonly IPlatformAuditRepository _auditRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<OperationalPurgeAuthorizationService> _logger;

    public OperationalPurgeAuthorizationService(
        ITenantContext tenant,
        IOperationalPurgeRepository purgeRepository,
        IPlatformAuditRepository auditRepository,
        IUnitOfWork unitOfWork,
        ILogger<OperationalPurgeAuthorizationService> logger)
    {
        _tenant = tenant;
        _purgeRepository = purgeRepository;
        _auditRepository = auditRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<OperationalPurgeAuthorizationDto?> CreateAsync(
        Guid storeId,
        CreateOperationalPurgeAuthorizationRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);

        if (storeId == Guid.Empty)
            throw new DomainValidationException("StoreId is required.");
        if (!Guid.TryParse(actor.ActorOid, out var approvedBy) || approvedBy == Guid.Empty)
            throw new DomainValidationException("Admin principal oid must be a GUID.");

        // F20: mint under RunAs(storeId); admin principal carries no StoreId.
        using (_tenant.RunAs(storeId, "operational-purge-authorization-mint"))
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var store = await _purgeRepository.GetStoreAsync(storeId, ct);
                if (store is null)
                    return null;

                var approvedAt = DateTime.UtcNow;
                var auth = OperationalPurgeAuthorization.Create(
                    storeId,
                    approvedBy,
                    approvedAt,
                    request.Reason);

                await _purgeRepository.AddAuthorizationAsync(auth, ct);

                var afterJson = JsonSerializer.Serialize(
                    new
                    {
                        id = auth.Id,
                        storeId = auth.StoreId,
                        approvedBy = auth.ApprovedBy,
                        approvedAt = auth.ApprovedAt,
                        expiresAt = auth.ExpiresAt,
                    },
                    JsonOptions);

                var audit = PlatformAudit.Create(
                    atUtc: approvedAt,
                    actorOid: actor.ActorOid,
                    actorTid: actor.ActorTid,
                    action: PlatformAudit.Actions.OperationalPurgeAuthorize,
                    resourceType: PlatformAudit.ResourceTypes.OperationalPurgeAuthorization,
                    resourceId: auth.Id.ToString("D"),
                    authTime: actor.AuthTime,
                    amrSummary: actor.AmrSummary,
                    acrsSummary: actor.AcrsSummary,
                    reason: request.Reason.Trim(),
                    correlationId: actor.CorrelationId,
                    beforeJson: null,
                    afterJson: afterJson);

                // Auth Reason ≤128; PlatformAudits.Reason ≤512 — both already validated by factories.
                await _auditRepository.AddAsync(audit, ct);
                await _unitOfWork.SaveChangesAsync(ct);

                // No Reason / PII at Info — StoreId + ids only (F20 / F16).
                _logger.LogInformation(
                    "Minted operational purge authorization {AuthorizationId} for store {StoreId} audit {AuditId}",
                    auth.Id,
                    storeId,
                    audit.Id);

                return new OperationalPurgeAuthorizationDto
                {
                    Id = auth.Id,
                    StoreId = auth.StoreId,
                    ApprovedBy = auth.ApprovedBy,
                    ApprovedAt = auth.ApprovedAt,
                    ExpiresAt = auth.ExpiresAt,
                    AuditId = audit.Id,
                };
            }, cancellationToken);
        }
    }
}
