using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

public sealed class RequestSelfServiceCancelCommand
{
    public required Guid StoreId { get; init; }
    public Guid? RequestedByUserId { get; init; }
    /// <summary><see cref="SubscriptionCancelReasons.Baja"/> or <see cref="SubscriptionCancelReasons.Arrepentimiento"/>.</summary>
    public required string Kind { get; init; }
    /// <summary>Optional Manager note (raw). Handler sanitizes; never logged.</summary>
    public string? Note { get; init; }
}

public abstract record RequestSelfServiceCancelResult
{
    public sealed record Ok(SubscriptionActionResultDto Response) : RequestSelfServiceCancelResult;
    public sealed record BadRequest(string Code, string Detail) : RequestSelfServiceCancelResult;
    public sealed record Conflict(string Code, string Detail) : RequestSelfServiceCancelResult;
    public sealed record NotFound(string Detail) : RequestSelfServiceCancelResult;
    public sealed record UpstreamUnavailable(string Code, string Detail) : RequestSelfServiceCancelResult;
}

public interface IRequestSelfServiceCancelHandler
{
    Task<RequestSelfServiceCancelResult> HandleAsync(
        RequestSelfServiceCancelCommand command,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// One command for botón de baja / arrepentimiento (#745): cancel platform MP preapproval,
/// <c>CancelByBaja</c>/<c>CancelByArrepentimiento</c>, event, request-log + acuse (HandledAt),
/// and (arrepentimiento) mark approved charges refund-pending.
/// <para>
/// Lock scope (Reviewer M2 / Data append-only): short FOR UPDATE eligibility txn → commit →
/// MP GET+cancel outside the DB transaction → short finalize txn that re-checks and INSERTs
/// the append-only request log (no UPDATE on request rows). Retry-safe: MP cancel is
/// idempotent; finalize re-locks; same-kind Cancelled replay returns the stored tramiteId.
/// </para>
/// </summary>
public sealed class RequestSelfServiceCancelHandler : IRequestSelfServiceCancelHandler
{
    public static readonly TimeSpan ArrepentimientoWindow = TimeSpan.FromDays(10);

    private readonly BillingOptions _billing;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionCancellationRequestRepository _cancelRequests;
    private readonly ISubscriptionConstanciaRepository _constancias;
    private readonly IStoreRepository _stores;
    private readonly IConstanciaTemplateRenderer _constanciaTemplate;
    private readonly IConstanciaDelivery _constanciaDelivery;
    private readonly IConstanciaViewDelivery _constanciaViewDelivery;
    private readonly ISubscriptionBillingLedger _ledger;
    private readonly IPlatformMercadoPagoClient _platformMp;
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _time;
    private readonly ILogger<RequestSelfServiceCancelHandler> _logger;

    public RequestSelfServiceCancelHandler(
        IOptions<BillingOptions> billing,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionCancellationRequestRepository cancelRequests,
        ISubscriptionConstanciaRepository constancias,
        IStoreRepository stores,
        IConstanciaTemplateRenderer constanciaTemplate,
        IConstanciaDelivery constanciaDelivery,
        IConstanciaViewDelivery constanciaViewDelivery,
        ISubscriptionBillingLedger ledger,
        IPlatformMercadoPagoClient platformMp,
        IStoreSubscriptionAccessCache accessCache,
        IUnitOfWork unitOfWork,
        TimeProvider time,
        ILogger<RequestSelfServiceCancelHandler> logger)
    {
        _billing = billing.Value;
        _subscriptions = subscriptions;
        _cancelRequests = cancelRequests;
        _constancias = constancias;
        _stores = stores;
        _constanciaTemplate = constanciaTemplate;
        _constanciaDelivery = constanciaDelivery;
        _constanciaViewDelivery = constanciaViewDelivery;
        _ledger = ledger;
        _platformMp = platformMp;
        _accessCache = accessCache;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = logger;
    }

    public async Task<RequestSelfServiceCancelResult> HandleAsync(
        RequestSelfServiceCancelCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_billing.SubscriptionsEnabled || !_billing.SelfServiceCancelEnabled)
            return new RequestSelfServiceCancelResult.NotFound("Esta acción todavía no está disponible.");

        var kind = NormalizeKind(command.Kind);
        if (kind is null)
        {
            return new RequestSelfServiceCancelResult.BadRequest(
                SelfServiceCancelErrorCodes.InvalidReason,
                "El motivo del trámite no es válido.");
        }

        if (!TrySanitizeNote(command.Note, out var note, out var noteError))
            return noteError!;

        // Phase 1 — short lock: eligibility / idempotent replay only (no outbound HTTP).
        var gate = await _unitOfWork.ExecuteInTransactionAsync(
            ct => AssessEligibilityAsync(command.StoreId, kind, ct),
            cancellationToken);
        if (gate.EarlyExit is not null)
            return gate.EarlyExit;

        // Phase 2 — MP outside any DB transaction (Reviewer M2). Security P3: GET + bind check first.
        if (!string.IsNullOrWhiteSpace(gate.MpPreapprovalId))
        {
            var bind = await VerifyAndCancelPreapprovalAsync(
                command.StoreId,
                gate.ExternalReference!,
                gate.MpPreapprovalId!,
                kind,
                cancellationToken);
            if (bind is not null)
                return bind;
        }

        // Phase 3 — short lock: re-check, mutate subscription, INSERT append-only request log.
        return await _unitOfWork.ExecuteInTransactionAsync(
            ct => FinalizeCancelAsync(
                command.StoreId,
                command.RequestedByUserId,
                kind,
                note,
                gate.MpPreapprovalId,
                ct),
            cancellationToken);
    }

    private async Task<EligibilityGate> AssessEligibilityAsync(
        Guid storeId,
        string kind,
        CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var sub = await _subscriptions.GetTrackedByStoreIdForUpdateAsync(storeId, cancellationToken);
        if (sub is null)
        {
            return EligibilityGate.Exit(new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "No hay una suscripción activa para esta tienda."));
        }

        if (sub.Status == SubscriptionStatus.Cancelled
            && string.Equals(sub.CancelReason, kind, StringComparison.Ordinal))
        {
            var existing = await _cancelRequests.FindLatestByStoreAndKindAsync(storeId, kind, cancellationToken);
            if (existing is null || string.IsNullOrWhiteSpace(existing.TramiteId))
            {
                return EligibilityGate.Exit(new RequestSelfServiceCancelResult.Conflict(
                    SelfServiceCancelErrorCodes.NotEligible,
                    "La suscripción ya está cancelada pero no encontramos el código de trámite."));
            }

            return EligibilityGate.Exit(Success(kind, existing.TramiteId, idempotent: true));
        }

        if (sub.Status == SubscriptionStatus.Cancelled)
        {
            return EligibilityGate.Exit(new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "La suscripción ya está cancelada."));
        }

        if (kind == SubscriptionCancelReasons.Arrepentimiento)
        {
            var window = EvaluateArrepentimientoWindow(sub, now);
            if (window is not null)
                return EligibilityGate.Exit(window);
        }

        return new EligibilityGate(
            EarlyExit: null,
            MpPreapprovalId: string.IsNullOrWhiteSpace(sub.MpPreapprovalId) ? null : sub.MpPreapprovalId,
            ExternalReference: sub.ExternalReference);
    }

    private async Task<RequestSelfServiceCancelResult?> VerifyAndCancelPreapprovalAsync(
        Guid storeId,
        string expectedExternalReference,
        string mpPreapprovalId,
        string kind,
        CancellationToken cancellationToken)
    {
        PlatformPreapprovalGetResult getResult;
        try
        {
            getResult = await _platformMp.GetPreapprovalAsync(mpPreapprovalId, cancellationToken);
        }
        catch (PlatformMercadoPagoUpstreamException)
        {
            _logger.LogWarning(
                "Self-service cancel MP GET upstream fault store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpUnavailable,
                "No se pudo cancelar la suscripción en Mercado Pago. Probá de nuevo en unos minutos.");
        }
        catch (PlatformMercadoPagoRequestException)
        {
            _logger.LogWarning(
                "Self-service cancel MP GET rejected store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpRejected,
                "Mercado Pago rechazó la cancelación. Probá de nuevo en unos minutos.");
        }

        // Security P3: empty expected ref must never bind (two empty strings must not match).
        if (string.IsNullOrWhiteSpace(expectedExternalReference))
        {
            _logger.LogWarning(
                "Self-service cancel MP preapproval bind mismatch (audit) store={StoreId} kind={Kind} preapprovalLen={Len} hasRemote={HasRemote} idMatch={IdMatch} refMatch={RefMatch} expectedRefLen={ExpectedRefLen} remoteRefLen={RemoteRefLen}",
                storeId,
                kind,
                mpPreapprovalId.Length,
                getResult is PlatformPreapprovalGetResult.Found,
                false,
                false,
                0,
                getResult is PlatformPreapprovalGetResult.Found f0
                    ? f0.Snapshot.ExternalReference?.Trim().Length ?? 0
                    : 0);
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.MpPreapprovalMismatch,
                "No se pudo verificar la suscripción en Mercado Pago. Contactá soporte.");
        }

        // Security #1264 P2: empty/malformed Id (Invalid) is NOT proof MP stopped billing — keep pending.
        if (getResult is PlatformPreapprovalGetResult.Invalid)
        {
            _logger.LogWarning(
                "Self-service cancel MP GET empty/malformed preapproval snapshot; keeping cancel pending store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpUnavailable,
                "No se pudo cancelar la suscripción en Mercado Pago. Probá de nuevo en unos minutos.");
        }

        // Explicit 404 only — prior MP cancel may remove the resource; finalize locally without Cancel.
        if (getResult is PlatformPreapprovalGetResult.NotFound)
        {
            _logger.LogInformation(
                "Self-service cancel MP GET 404 for stored preapproval; treating as already cancelled store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return null;
        }

        if (getResult is not PlatformPreapprovalGetResult.Found { Snapshot: var remote })
        {
            _logger.LogWarning(
                "Self-service cancel MP GET unexpected outcome; keeping cancel pending store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpUnavailable,
                "No se pudo cancelar la suscripción en Mercado Pago. Probá de nuevo en unos minutos.");
        }

        var remoteId = remote.Id?.Trim() ?? string.Empty;
        var remoteRef = remote.ExternalReference?.Trim() ?? string.Empty;
        var idOk = string.Equals(remoteId, mpPreapprovalId.Trim(), StringComparison.Ordinal);
        if (!idOk)
        {
            _logger.LogWarning(
                "Self-service cancel MP preapproval bind mismatch (audit) store={StoreId} kind={Kind} preapprovalLen={Len} hasRemote={HasRemote} idMatch={IdMatch} refMatch={RefMatch} expectedRefLen={ExpectedRefLen} remoteRefLen={RemoteRefLen}",
                storeId,
                kind,
                mpPreapprovalId.Length,
                true,
                false,
                false,
                expectedExternalReference.Length,
                remoteRef.Length);
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.MpPreapprovalMismatch,
                "No se pudo verificar la suscripción en Mercado Pago. Contactá soporte.");
        }

        // Already cancelled at MP (id match) — skip Cancel; finalize locally.
        if (string.Equals(remote.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "Self-service cancel MP preapproval already cancelled; finalizing store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return null;
        }

        // Live remote: require non-empty ExternalReference bind before Cancel.
        var refOk = !string.IsNullOrEmpty(remoteRef)
            && string.Equals(remoteRef, expectedExternalReference, StringComparison.Ordinal);
        if (!refOk)
        {
            _logger.LogWarning(
                "Self-service cancel MP preapproval bind mismatch (audit) store={StoreId} kind={Kind} preapprovalLen={Len} hasRemote={HasRemote} idMatch={IdMatch} refMatch={RefMatch} expectedRefLen={ExpectedRefLen} remoteRefLen={RemoteRefLen}",
                storeId,
                kind,
                mpPreapprovalId.Length,
                true,
                true,
                false,
                expectedExternalReference.Length,
                remoteRef.Length);
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.MpPreapprovalMismatch,
                "No se pudo verificar la suscripción en Mercado Pago. Contactá soporte.");
        }

        try
        {
            await _platformMp.CancelPreapprovalAsync(mpPreapprovalId, cancellationToken);
        }
        catch (PlatformMercadoPagoUpstreamException)
        {
            _logger.LogWarning(
                "Self-service cancel MP upstream fault store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpUnavailable,
                "No se pudo cancelar la suscripción en Mercado Pago. Probá de nuevo en unos minutos.");
        }
        catch (PlatformMercadoPagoRequestException)
        {
            _logger.LogWarning(
                "Self-service cancel MP rejected store={StoreId} kind={Kind} preapprovalLen={Len}",
                storeId,
                kind,
                mpPreapprovalId.Length);
            return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                SelfServiceCancelErrorCodes.MpRejected,
                "Mercado Pago rechazó la cancelación. Probá de nuevo en unos minutos.");
        }

        return null;
    }

    private async Task<RequestSelfServiceCancelResult> FinalizeCancelAsync(
        Guid storeId,
        Guid? requestedByUserId,
        string kind,
        string? note,
        string? mpPreapprovalId,
        CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var sub = await _subscriptions.GetTrackedByStoreIdForUpdateAsync(storeId, cancellationToken);
        if (sub is null)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "No hay una suscripción activa para esta tienda.");
        }

        // Race / recovery: another request (or prior finalize) already completed same kind.
        if (sub.Status == SubscriptionStatus.Cancelled
            && string.Equals(sub.CancelReason, kind, StringComparison.Ordinal))
        {
            var existing = await _cancelRequests.FindLatestByStoreAndKindAsync(storeId, kind, cancellationToken);
            if (existing is null || string.IsNullOrWhiteSpace(existing.TramiteId))
            {
                return new RequestSelfServiceCancelResult.Conflict(
                    SelfServiceCancelErrorCodes.NotEligible,
                    "La suscripción ya está cancelada pero no encontramos el código de trámite.");
            }

            return Success(kind, existing.TramiteId, idempotent: true);
        }

        if (sub.Status == SubscriptionStatus.Cancelled)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "La suscripción ya está cancelada.");
        }

        if (kind == SubscriptionCancelReasons.Arrepentimiento)
        {
            var window = EvaluateArrepentimientoWindow(sub, now);
            if (window is not null)
                return window;
        }

        StoreSubscriptionEvent? statusEvent;
        try
        {
            statusEvent = kind == SubscriptionCancelReasons.Arrepentimiento
                ? sub.CancelByArrepentimiento(now)
                : sub.CancelByBaja(now);
        }
        catch (DomainValidationException)
        {
            // Security P3: never surface English domain text on the cancel race.
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "La suscripción ya está cancelada.");
        }

        if (statusEvent is not null)
            await _subscriptions.AddEventAsync(statusEvent, cancellationToken);

        IReadOnlyList<SubscriptionCharge> approvedCharges = Array.Empty<SubscriptionCharge>();
        if (kind == SubscriptionCancelReasons.Arrepentimiento)
        {
            approvedCharges = await _ledger.ListApprovedChargesForSubscriptionAsync(sub.Id, cancellationToken);
            foreach (var charge in approvedCharges)
                charge.MarkRefundPending(now);
        }

        // Legal: IsRefundDecided from refund status only (always true for baja; false while any
        // approved charge remains RefundPending). Never from stored DecidedAt/EffectiveAt.
        var isRefundDecided = ConstanciaArt10TerEmailGate.IsRefundDecided(kind, approvedCharges);

        var tramiteId = NewTramiteId(kind, now);
        // Note is stored plain text; intentionally never passed to the logger.
        // Append-only INSERT (Data M1 / Reviewer M2): no UPDATE path on this table.
        var requestLog = SubscriptionCancellationRequest.Create(
            storeId,
            sub.Id,
            kind,
            tramiteId,
            now,
            requestedByUserId,
            note,
            mpPreapprovalId ?? sub.MpPreapprovalId);
        await _cancelRequests.AddAsync(requestLog, cancellationToken);

        // #745 B2 / #1005b: constancia record + Legal #1173 renderer.
        // Channel stays Pendiente until EmailConstanciaDelivery marks Delivered (flag off by default).
        var store = await _stores.GetByIdAsync(storeId, cancellationToken);
        var storeName = store?.Name ?? string.Empty;
        // When undecided, omit DecidedAt/EffectiveAt from the template and store NULL (#745 B2 /
        // #1184 blocker 7); IsReady blocks constancia email until the refund settles and the
        // settle-time version-2 constancia carries the real decision dates.
        var isArrepentimiento = kind == SubscriptionCancelReasons.Arrepentimiento;
        DateTime? decidedForTemplate = isRefundDecided ? now : null;
        DateTime? effectiveForTemplate = isRefundDecided ? now : null;
        DateTime? decidedForRow = isRefundDecided ? now : null;
        DateTime? effectiveForRow = isRefundDecided ? now : null;
        var content = _constanciaTemplate.Render(new ConstanciaTemplateModel
        {
            TramiteId = tramiteId,
            StoreId = storeId,
            StoreName = storeName,
            Kind = kind,
            RequestedAtUtc = now,

            IssuedAtUtc = now,
            DecidedAtUtc = decidedForTemplate,
            EffectiveAtUtc = effectiveForTemplate,
            KindIsBaja = kind == SubscriptionCancelReasons.Baja,
            KindIsArrepentimiento = isArrepentimiento,
            IsRefundDecided = isRefundDecided,
            // Persist without delivery row until EmailConstanciaDelivery succeeds.
            HasDeliveryChannel = false,
        });
        // Legal: ContentBody is template-only — never interpolate Manager Note free text.
        var constancia = SubscriptionConstancia.Create(
            storeId,
            sub.Id,
            requestLog.Id,
            kind,
            tramiteId,
            requestedAtUtc: now,
            contentBody: content,
            templateKey: _constanciaTemplate.TemplateKey,
            createdAtUtc: now,
            decidedAtUtc: decidedForRow,
            effectiveAtUtc: effectiveForRow);
        await _constancias.AddAsync(constancia, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _accessCache.Invalidate(storeId);

        // #1207: when ConstanciaViewEnabled, record Mi suscripción Delivered (clears 72h sweep).
        // Independent of ConstanciaEmailDeliveryEnabled / acuse email.
        try
        {
            await _constanciaViewDelivery.MarkAvailableAsync(constancia, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(
                ex,
                "Constancia view delivery failed after cancel commit store={StoreId} kind={Kind} tramiteLen={TramiteLen} constanciaId={ConstanciaId}",
                storeId,
                kind,
                tramiteId.Length,
                constancia.Id);
        }

        // L4: baja/constancia already committed — delivery failures must not fail the user response.
        try
        {
            // Acuse delivery is gated by Billing:AcuseEmailDeliveryEnabled (default off; #1206).
            await _constanciaDelivery.DeliverAsync(constancia, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(
                ex,
                "Constancia delivery failed after cancel commit store={StoreId} kind={Kind} tramiteLen={TramiteLen} constanciaId={ConstanciaId}",
                storeId,
                kind,
                tramiteId.Length,
                constancia.Id);
        }

        _logger.LogInformation(
            "Self-service cancel recorded store={StoreId} kind={Kind} tramiteLen={TramiteLen} hadMp={HadMp} constanciaId={ConstanciaId}",
            storeId,
            kind,
            tramiteId.Length,
            !string.IsNullOrWhiteSpace(mpPreapprovalId ?? sub.MpPreapprovalId),
            constancia.Id);

        return Success(kind, tramiteId, idempotent: false);
    }

    private static RequestSelfServiceCancelResult? EvaluateArrepentimientoWindow(
        StoreSubscription sub,
        DateTime nowUtc)
    {
        // Primer contrato oneroso ≈ CurrentPeriodStart (set on first paid activation).
        // Trial / unpaid → not eligible for arrepentimiento (UI steers to baja).
        if (sub.CurrentPeriodStart is not { } start)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.NotEligible,
                "El arrepentimiento aplica al primer contrato oneroso. Si estás en prueba, usá la baja de servicio.");
        }

        var startUtc = DateTime.SpecifyKind(start, DateTimeKind.Utc);
        if (nowUtc - startUtc > ArrepentimientoWindow)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                SelfServiceCancelErrorCodes.WindowClosed,
                "Pasaron más de 10 días corridos desde el primer contrato oneroso.");
        }

        return null;
    }

    private static RequestSelfServiceCancelResult.Ok Success(string kind, string tramiteId, bool idempotent)
    {
        var message = kind == SubscriptionCancelReasons.Arrepentimiento
            ? (idempotent
                ? "Tu arrepentimiento ya estaba registrado."
                : "Arrepentimiento registrado.")
            : (idempotent
                ? "Tu baja ya estaba registrada."
                : "Baja registrada.");

        return new RequestSelfServiceCancelResult.Ok(new SubscriptionActionResultDto
        {
            Ok = true,
            Message = message,
            TramiteId = tramiteId,
        });
    }

    private static string? NormalizeKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        if (string.Equals(raw.Trim(), SubscriptionCancelReasons.Baja, StringComparison.OrdinalIgnoreCase))
            return SubscriptionCancelReasons.Baja;
        if (string.Equals(raw.Trim(), SubscriptionCancelReasons.Arrepentimiento, StringComparison.OrdinalIgnoreCase))
            return SubscriptionCancelReasons.Arrepentimiento;
        return null;
    }

    /// <summary>
    /// Trim, reject if longer than 500 after trim, strip control chars, store plain text.
    /// </summary>
    internal static bool TrySanitizeNote(
        string? raw,
        out string? note,
        out RequestSelfServiceCancelResult.BadRequest? error)
    {
        note = null;
        error = null;
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        var trimmed = raw.Trim();
        if (trimmed.Length > SubscriptionCancellationRequest.NoteMaxLength)
        {
            error = new RequestSelfServiceCancelResult.BadRequest(
                SelfServiceCancelErrorCodes.NoteTooLong,
                $"La nota no puede superar {SubscriptionCancellationRequest.NoteMaxLength} caracteres.");
            return false;
        }

        var sb = new StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch) && ch is not '\t')
                continue;
            sb.Append(ch);
        }

        var cleaned = sb.ToString().Trim();
        note = cleaned.Length == 0 ? null : cleaned;
        return true;
    }

    private static string NewTramiteId(string kind, DateTime nowUtc)
    {
        var prefix = kind == SubscriptionCancelReasons.Arrepentimiento ? "ARR" : "BAJA";
        // Non-empty, ≤64: PREFIX-yyyyMMdd-<12 hex>
        var suffix = Guid.NewGuid().ToString("N")[..12];
        return $"{prefix}-{nowUtc:yyyyMMdd}-{suffix}";
    }

    private sealed record EligibilityGate(
        RequestSelfServiceCancelResult? EarlyExit,
        string? MpPreapprovalId,
        string? ExternalReference)
    {
        public static EligibilityGate Exit(RequestSelfServiceCancelResult result) =>
            new(EarlyExit: result, MpPreapprovalId: null, ExternalReference: null);
    }
}
