using System.Text;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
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
/// and (arrepentimiento) mark approved charges refund-pending. Retry-safe when MP succeeds
/// but the DB write fails (MP cancel is idempotent; DB rewrite on retry).
/// </summary>
public sealed class RequestSelfServiceCancelHandler : IRequestSelfServiceCancelHandler
{
    public static readonly TimeSpan ArrepentimientoWindow = TimeSpan.FromDays(10);

    private readonly BillingOptions _billing;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionCancellationRequestRepository _cancelRequests;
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
                "invalid_reason",
                "El motivo del trámite no es válido.");
        }

        if (!TrySanitizeNote(command.Note, out var note, out var noteError))
            return noteError!;

        // MP cancel happens inside the locked path after eligibility, before DB mutate —
        // so a crash after MP still leaves Cancelled=false and retry cancels MP again (idempotent).
        return await _unitOfWork.ExecuteInTransactionAsync(
            ct => ExecuteAsync(command.StoreId, command.RequestedByUserId, kind, note, ct),
            cancellationToken);
    }

    private async Task<RequestSelfServiceCancelResult> ExecuteAsync(
        Guid storeId,
        Guid? requestedByUserId,
        string kind,
        string? note,
        CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var sub = await _subscriptions.GetTrackedByStoreIdForUpdateAsync(storeId, cancellationToken);
        if (sub is null)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                "not_eligible",
                "No hay una suscripción activa para esta tienda.");
        }

        // Idempotent replay: already Cancelled with same reason → same tramiteId, no second MP cancel.
        if (sub.Status == SubscriptionStatus.Cancelled
            && string.Equals(sub.CancelReason, kind, StringComparison.Ordinal))
        {
            var existing = await _cancelRequests.FindLatestByStoreAndKindAsync(storeId, kind, cancellationToken);
            if (existing is null || string.IsNullOrWhiteSpace(existing.TramiteId))
            {
                return new RequestSelfServiceCancelResult.Conflict(
                    "not_eligible",
                    "La suscripción ya está cancelada pero no encontramos el código de trámite.");
            }

            return Success(kind, existing.TramiteId, idempotent: true);
        }

        if (sub.Status == SubscriptionStatus.Cancelled)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                "not_eligible",
                "La suscripción ya está cancelada.");
        }

        if (kind == SubscriptionCancelReasons.Arrepentimiento)
        {
            var window = EvaluateArrepentimientoWindow(sub, now);
            if (window is not null)
                return window;
        }

        // Cancel platform preapproval first (idempotent). Safe to retry if DB write fails after.
        var mpId = sub.MpPreapprovalId;
        if (!string.IsNullOrWhiteSpace(mpId))
        {
            try
            {
                await _platformMp.CancelPreapprovalAsync(mpId, cancellationToken);
            }
            catch (PlatformMercadoPagoUpstreamException)
            {
                _logger.LogWarning(
                    "Self-service cancel MP upstream fault store={StoreId} kind={Kind} preapprovalLen={Len}",
                    storeId,
                    kind,
                    mpId.Length);
                return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                    "mp_unavailable",
                    "No se pudo cancelar la suscripción en Mercado Pago. Probá de nuevo en unos minutos.");
            }
            catch (PlatformMercadoPagoRequestException)
            {
                _logger.LogWarning(
                    "Self-service cancel MP rejected store={StoreId} kind={Kind} preapprovalLen={Len}",
                    storeId,
                    kind,
                    mpId.Length);
                return new RequestSelfServiceCancelResult.UpstreamUnavailable(
                    "mp_rejected",
                    "Mercado Pago rechazó la cancelación. Probá de nuevo en unos minutos.");
            }
        }

        StoreSubscriptionEvent? statusEvent;
        try
        {
            statusEvent = kind == SubscriptionCancelReasons.Arrepentimiento
                ? sub.CancelByArrepentimiento(now)
                : sub.CancelByBaja(now);
        }
        catch (DomainValidationException ex)
        {
            return new RequestSelfServiceCancelResult.Conflict("not_eligible", ex.Message);
        }

        if (statusEvent is not null)
            await _subscriptions.AddEventAsync(statusEvent, cancellationToken);

        if (kind == SubscriptionCancelReasons.Arrepentimiento)
        {
            var charges = await _ledger.ListApprovedChargesForSubscriptionAsync(sub.Id, cancellationToken);
            foreach (var charge in charges)
                charge.MarkRefundPending(now);
        }

        var tramiteId = NewTramiteId(kind, now);
        // Note is stored plain text; intentionally never passed to the logger.
        var requestLog = SubscriptionCancellationRequest.Create(
            storeId,
            sub.Id,
            kind,
            tramiteId,
            now,
            requestedByUserId,
            note,
            mpId);
        await _cancelRequests.AddAsync(requestLog, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _accessCache.Invalidate(storeId);

        _logger.LogInformation(
            "Self-service cancel recorded store={StoreId} kind={Kind} tramiteLen={TramiteLen} hadMp={HadMp}",
            storeId,
            kind,
            tramiteId.Length,
            !string.IsNullOrWhiteSpace(mpId));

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
                "not_eligible",
                "El arrepentimiento aplica al primer contrato oneroso. Si estás en prueba, usá la baja de servicio.");
        }

        var startUtc = DateTime.SpecifyKind(start, DateTimeKind.Utc);
        if (nowUtc - startUtc > ArrepentimientoWindow)
        {
            return new RequestSelfServiceCancelResult.Conflict(
                "window_closed",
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
                "note_too_long",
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
}
