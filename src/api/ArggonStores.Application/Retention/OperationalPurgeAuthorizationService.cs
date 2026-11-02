using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Retention;

/// <summary>
/// #1003b-auth / F20 — PlatformAdmin mint of OperationalPurgeAuthorization via
/// migrator-owned <c>purge_authorization_mint</c> (SECURITY DEFINER).
/// Always under <c>RunAs(storeId)</c>; never <c>RunAsPlatform</c> / <c>IgnoreQueryFilters</c>.
/// </summary>
public sealed class OperationalPurgeAuthorizationService : IOperationalPurgeAuthorizationService
{
    private readonly ITenantContext _tenant;
    private readonly IOperationalPurgeRepository _purgeRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<OperationalPurgeAuthorizationService> _logger;

    public OperationalPurgeAuthorizationService(
        ITenantContext tenant,
        IOperationalPurgeRepository purgeRepository,
        IUnitOfWork unitOfWork,
        ILogger<OperationalPurgeAuthorizationService> logger)
    {
        _tenant = tenant;
        _purgeRepository = purgeRepository;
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
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 128)
            throw new DomainValidationException("Reason is required and must be ≤128 chars.");

        // F20: mint under RunAs(storeId); admin principal carries no StoreId.
        using (_tenant.RunAs(storeId, "operational-purge-authorization-mint"))
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var store = await _purgeRepository.GetStoreAsync(storeId, ct);
                if (store is null)
                    return null;

                // Function sets ApprovedAt/ExpiresAt (+24h) and writes PlatformAudits itself —
                // no separate app PlatformAudits write (avoids duplicates).
                var minted = await _purgeRepository.MintAuthorizationAsync(
                    storeId,
                    request.Reason.Trim(),
                    actor.ActorOid,
                    actor.ActorTid,
                    actor.AuthTime,
                    actor.AmrSummary,
                    actor.AcrsSummary,
                    actor.CorrelationId,
                    ct);

                // No Reason / PII at Info — StoreId + ids only (F20 / F16).
                _logger.LogInformation(
                    "Minted operational purge authorization {AuthorizationId} for store {StoreId} audit {AuditId}",
                    minted.AuthorizationId,
                    storeId,
                    minted.AuditId);

                return new OperationalPurgeAuthorizationDto
                {
                    Id = minted.AuthorizationId,
                    StoreId = storeId,
                    ApprovedBy = minted.ApprovedBy,
                    ApprovedAt = minted.ApprovedAt,
                    ExpiresAt = minted.ExpiresAt,
                    AuditId = minted.AuditId,
                };
            }, cancellationToken);
        }
    }
}
