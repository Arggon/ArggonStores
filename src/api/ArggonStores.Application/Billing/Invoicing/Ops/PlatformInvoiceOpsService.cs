using System.Globalization;
using System.Text.Json;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Application.Billing.Invoicing.Ops;

/// <summary>
/// #1266 ops visibility + audited resolution for parked <c>NeedsReceptor</c> hooks
/// (<c>task-1266-needsreceptor-out-of-window-ops</c>).
/// <para>
/// <b>Visibility:</b> bounded cross-tenant read (aggregate + ≤<see cref="MaxLimit"/> rows) under
/// <c>RunAsPlatform</c>; this is what replaces "only a Warning log" for an owed invoice.
/// </para>
/// <para>
/// <b>Resolution:</b> two audited transitions, both restricted to ops-owned (non-data) park codes
/// and to hooks with no invoice row:
/// <list type="bullet">
/// <item>re-date an <c>OUTSIDE_CBTEFCH_WINDOW</c> park to an ART date inside the official window
/// (never before the charge's ART date, never in the future) and re-queue it as Pending — the
/// flag-gated worker still decides whether/when to issue; nothing is issued by this action;</item>
/// <item>close it as <c>NotInvoiceable</c> with a required reason — terminal, no fiscal document,
/// no fiscal snapshot touched.</item>
/// </list>
/// </para>
/// <para>
/// <b>Audit:</b> the CAS and the insert-only <c>PlatformAudits</c> row commit in one transaction
/// (actor oid/tid/auth_time/amr/acr, reason, before/after status JSON without PII). No hand-typed
/// CAE exists on this surface and <c>PlatformSubscriptionInvoices</c> is never written.
/// </para>
/// </summary>
public sealed class PlatformInvoiceOpsService : IPlatformInvoiceOpsService
{
    /// <summary>Allowlisted <c>RunAsPlatform</c> reason for the admin read path.</summary>
    public const string PlatformReadReason = "platform-invoice-parked-hooks-read";

    /// <summary>Allowlisted <c>RunAsPlatform</c> reason for the pre-CAS resolution read.</summary>
    public const string PlatformResolveReason = "platform-invoice-parked-hook-resolve";

    /// <summary>Store scope used for both resolution writes (ADR-0008).</summary>
    public const string StoreResolveReason = "platform-invoice-parked-hook-resolve-store";

    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;
    public const int MaxReasonLength = 512;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly ITenantContext _tenant;
    private readonly IPlatformInvoiceOpsRepository _repository;
    private readonly IPlatformAuditRepository _auditRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlatformInvoiceOpsService> _logger;

    public PlatformInvoiceOpsService(
        ITenantContext tenant,
        IPlatformInvoiceOpsRepository repository,
        IPlatformAuditRepository auditRepository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        ILogger<PlatformInvoiceOpsService> logger)
    {
        _tenant = tenant;
        _repository = repository;
        _auditRepository = auditRepository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<PlatformInvoiceParkedHooksResponse> GetParkedHooksAsync(
        int take,
        CancellationToken cancellationToken = default)
    {
        var limit = take < 1 ? DefaultLimit : Math.Min(take, MaxLimit);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        ParkedInvoiceSummary summary;
        IReadOnlyList<ParkedInvoiceHookRow> rows;
        using (_tenant.RunAsPlatform(PlatformReadReason))
        {
            summary = await _repository.GetParkedSummaryAsync(cancellationToken);
            rows = await _repository.ListParkedNeedsReceptorAsync(limit, cancellationToken);
        }

        var dataCount = summary.CountsByCode
            .Where(c => PlatformInvoiceParkCodes.IsDataPark(c.ErrorCode))
            .Sum(c => c.Count);

        var hooks = rows.Select(r => ToDto(r, now)).ToList();
        return new PlatformInvoiceParkedHooksResponse(
            TotalParked: summary.TotalParked,
            DataParkCount: dataCount,
            NonDataParkCount: summary.TotalParked - dataCount,
            Limit: limit,
            Truncated: summary.TotalParked > hooks.Count,
            OldestCreatedAtUtc: summary.OldestCreatedAtUtc,
            Hooks: hooks);
    }

    public async Task<ParkedInvoiceHookResolutionDto?> RequeueWithInvoiceDateAsync(
        Guid hookId,
        RequeueParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (hookId == Guid.Empty)
            throw new DomainValidationException("HookId is required.");

        var reason = NormalizeReason(request.Reason);
        if (request.InvoiceDate is not { } invoiceDate)
            throw new DomainValidationException("InvoiceDate is required (ART business date, yyyy-MM-dd).");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var state = await ReadStateAsync(hookId, cancellationToken);
        if (state is null)
            return null;

        EnsureResolvable(state);
        if (!string.Equals(state.LastErrorCode, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, StringComparison.Ordinal))
        {
            // Only the CbteFch-window park has a date to resolve; other ops codes can only be closed.
            throw new PlatformInvoiceHookConflictException(PlatformInvoiceHookConflictException.WrongParkCode);
        }

        var originalArtDate = PlatformCbteFchWindow.ToIssueDate(state.CreatedAtUtc);
        var todayArtDate = PlatformCbteFchWindow.ToIssueDate(now);
        if (invoiceDate < originalArtDate)
        {
            throw new DomainValidationException(
                "InvoiceDate cannot be earlier than the hook's ART created date (never backdate a Factura C).");
        }

        if (invoiceDate > todayArtDate)
            throw new DomainValidationException("InvoiceDate cannot be in the future (ART).");
        if (!PlatformCbteFchWindow.IsWithin(PlatformFacturaCMoney.ConceptoServicios, invoiceDate, now))
        {
            throw new DomainValidationException(
                $"InvoiceDate must be inside the official ±{PlatformCbteFchWindow.ServiceWindowDays}-day ART window for the service concept.");
        }

        return await ApplyResolutionAsync(
            state,
            actor,
            reason,
            requeueWithDate: invoiceDate,
            now,
            cancellationToken);
    }

    public async Task<ParkedInvoiceHookResolutionDto?> CloseAsNotInvoiceableAsync(
        Guid hookId,
        CloseParkedInvoiceHookRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);
        if (hookId == Guid.Empty)
            throw new DomainValidationException("HookId is required.");

        var reason = NormalizeReason(request.Reason);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var state = await ReadStateAsync(hookId, cancellationToken);
        if (state is null)
            return null;

        EnsureResolvable(state);

        return await ApplyResolutionAsync(
            state,
            actor,
            reason,
            requeueWithDate: null,
            now,
            cancellationToken);
    }

    private async Task<ParkedInvoiceHookState?> ReadStateAsync(Guid hookId, CancellationToken cancellationToken)
    {
        using (_tenant.RunAsPlatform(PlatformResolveReason))
        {
            return await _repository.FindHookStateAsync(hookId, cancellationToken);
        }
    }

    private async Task<ParkedInvoiceHookResolutionDto> ApplyResolutionAsync(
        ParkedInvoiceHookState state,
        PlatformAuditActor actor,
        string reason,
        DateOnly? requeueWithDate,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var requeue = requeueWithDate is not null;
        var beforeStatus = ((SubscriptionInvoiceHookStatus)state.Status).ToString();

        using (_tenant.RunAs(state.StoreId, StoreResolveReason))
        {
            return await _unitOfWork.ExecuteInTransactionAsync(async transactionToken =>
            {
                var updated = requeue
                    ? await _repository.TryRequeueWithInvoiceDateAsync(
                        state.HookId,
                        state.StoreId,
                        state.LastErrorCode!,
                        requeueWithDate!.Value,
                        now,
                        transactionToken)
                    : await _repository.TryCloseAsNotInvoiceableAsync(
                        state.HookId,
                        state.StoreId,
                        state.LastErrorCode!,
                        now,
                        transactionToken);

                if (!updated)
                {
                    // The row changed between the read and the CAS (receptor promotion, another
                    // ops session, or a re-park): the CAS leaves it untouched and the operator retries.
                    throw new PlatformInvoiceHookConflictException(
                        PlatformInvoiceHookConflictException.LostCompareAndSwap);
                }

                var afterStatus = requeue
                    ? SubscriptionInvoiceHookStatus.Pending.ToString()
                    : SubscriptionInvoiceHookStatus.NotInvoiceable.ToString();
                var audit = PlatformAudit.Create(
                    atUtc: now,
                    actorOid: actor.ActorOid,
                    actorTid: actor.ActorTid,
                    action: requeue
                        ? PlatformAudit.Actions.InvoiceHookRequeueWithDate
                        : PlatformAudit.Actions.InvoiceHookCloseNotInvoiceable,
                    resourceType: PlatformAudit.ResourceTypes.SubscriptionInvoiceHook,
                    resourceId: state.HookId.ToString("D"),
                    authTime: actor.AuthTime,
                    amrSummary: actor.AmrSummary,
                    acrsSummary: actor.AcrsSummary,
                    reason: reason,
                    correlationId: actor.CorrelationId,
                    beforeJson: Snapshot(beforeStatus, state.LastErrorCode, state.InvoiceDateOverride),
                    afterJson: Snapshot(afterStatus, requeue ? null : state.LastErrorCode, requeueWithDate));

                await _auditRepository.AddAsync(audit, transactionToken);
                await _unitOfWork.SaveChangesAsync(transactionToken);

                // No reason text / amount / PII at Information: ids + action + audit id only.
                _logger.LogInformation(
                    "Platform invoice hook {HookId} store {StoreId} resolved {Action} audit {AuditId}",
                    state.HookId,
                    state.StoreId,
                    audit.Action,
                    audit.Id);

                return new ParkedInvoiceHookResolutionDto(
                    state.HookId,
                    state.StoreId,
                    afterStatus,
                    requeue ? requeueWithDate : state.InvoiceDateOverride,
                    audit.Id);
            }, cancellationToken);
        }
    }

    private static void EnsureResolvable(ParkedInvoiceHookState state)
    {
        if ((SubscriptionInvoiceHookStatus)state.Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new PlatformInvoiceHookConflictException(PlatformInvoiceHookConflictException.HookNotParked);
        if (state.HasInvoiceRow)
        {
            // Legal: never touch a hook that already has fiscal evidence (CAE/number snapshot).
            throw new PlatformInvoiceHookConflictException(PlatformInvoiceHookConflictException.InvoiceEvidencePresent);
        }
        if (PlatformInvoiceParkCodes.IsDataPark(state.LastErrorCode))
        {
            // The store fixes receptor data itself; ops must not close or re-date this park.
            throw new PlatformInvoiceHookConflictException(PlatformInvoiceHookConflictException.DataParkStoreOwned);
        }
        if (string.IsNullOrWhiteSpace(state.LastErrorCode))
        {
            throw new PlatformInvoiceHookConflictException(PlatformInvoiceHookConflictException.HookNotParked);
        }
    }

    private static PlatformInvoiceParkedHookDto ToDto(ParkedInvoiceHookRow row, DateTime now)
    {
        var kind = PlatformInvoiceParkCodes.KindOf(row.LastErrorCode);
        var isDataPark = PlatformInvoiceParkCodes.IsDataPark(row.LastErrorCode);
        var outsideWindowNow = !PlatformCbteFchWindow.IsWithin(
            PlatformFacturaCMoney.ConceptoServicios,
            row.InvoiceDateOverride ?? PlatformCbteFchWindow.ToIssueDate(row.CreatedAtUtc),
            now);
        var resolvable = !isDataPark && !row.HasInvoiceRow;
        var canRequeue = resolvable
            && outsideWindowNow
            && string.Equals(row.LastErrorCode, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, StringComparison.Ordinal);
        var ageHours = row.CreatedAtUtc > now ? 0 : (int)(now - row.CreatedAtUtc).TotalHours;

        return new PlatformInvoiceParkedHookDto(
            HookId: row.HookId,
            StoreId: row.StoreId,
            StoreSubscriptionId: row.StoreSubscriptionId,
            AuthorizedPaymentId: row.AuthorizedPaymentId,
            AmountArs: row.AmountArs,
            ErrorCode: row.LastErrorCode,
            Kind: kind,
            CreatedAtUtc: row.CreatedAtUtc,
            AgeHours: ageHours,
            ReceptorRequeuedAtUtc: row.ReceptorRequeuedAtUtc,
            InvoiceDateOverride: row.InvoiceDateOverride,
            HasInvoiceRow: row.HasInvoiceRow,
            OutsideWindowNow: outsideWindowNow,
            CanRequeueWithDate: canRequeue,
            CanClose: resolvable);
    }

    private static string NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("Reason is required.");

        // Insert-only audit text: strip control characters and bound the length (Security).
        var cleaned = new string(reason.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length is 0 or > MaxReasonLength)
            throw new DomainValidationException($"Reason must be 1..{MaxReasonLength} characters.");
        return cleaned;
    }

    private static string Snapshot(string status, string? errorCode, DateOnly? invoiceDateOverride) =>
        JsonSerializer.Serialize(
            new
            {
                status,
                errorCode,
                invoiceDateOverride = invoiceDateOverride?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            },
            JsonOptions);
}
