using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Billing;
using ArggonStores.Shared.Payment;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;





public sealed class StartPreapprovalRequest
{
    public string? ReturnUrl { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}

public interface IStartPreapprovalHandler
{
    Task<StartPreapprovalResult> HandleAsync(
        Guid storeId,
        StartPreapprovalRequest request,
        CancellationToken cancellationToken = default);
}

public abstract record StartPreapprovalResult
{
    public sealed record Ok(StartPreapprovalResponseDto Response) : StartPreapprovalResult;
    public sealed record FlagOff : StartPreapprovalResult;
    public sealed record BadRequest(string Code, string Detail) : StartPreapprovalResult;
    public sealed record Conflict(string Code, string Detail) : StartPreapprovalResult;
    public sealed record NotFound(string Detail) : StartPreapprovalResult;

    public sealed record UpstreamUnavailable(string Code, string Detail) : StartPreapprovalResult;
}

public sealed class StartPreapprovalHandler : IStartPreapprovalHandler
{
    private static readonly HashSet<string> ForbiddenClientFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "amount",
        "amountArs",
        "planCode",
        "planId",
        "preapprovalPlanId",
        "preapproval_plan_id",
        "transaction_amount",
        "transactionAmount",
    };





    public const string ReceptorIncompleteCode = "receptor_incomplete";

    private readonly BillingOptions _billing;
    private readonly CorsOriginOptions _cors;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionPlanRepository _plans;
    private readonly IReceptorProfileRepository _receptors;
    private readonly IReceptorConditionCatalog _receptorConditions;
    private readonly IOptionsMonitor<BillingReceptorOptions> _receptorOptions;
    private readonly IPlatformMercadoPagoClient _platformMp;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _time;

    public StartPreapprovalHandler(
        IOptions<BillingOptions> billing,
        IOptions<CorsOriginOptions> cors,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository plans,
        IReceptorProfileRepository receptors,
        IReceptorConditionCatalog receptorConditions,
        IOptionsMonitor<BillingReceptorOptions> receptorOptions,
        IPlatformMercadoPagoClient platformMp,
        IUnitOfWork unitOfWork,
        TimeProvider time)
    {
        _billing = billing.Value;
        _cors = cors.Value;
        _subscriptions = subscriptions;
        _plans = plans;
        _receptors = receptors;
        _receptorConditions = receptorConditions;
        _receptorOptions = receptorOptions;
        _platformMp = platformMp;
        _unitOfWork = unitOfWork;
        _time = time;
    }

    public async Task<StartPreapprovalResult> HandleAsync(
        Guid storeId,
        StartPreapprovalRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_billing.SubscriptionsEnabled)
            return new StartPreapprovalResult.FlagOff();

        if (HasForbiddenClientFields(request))
        {
            return new StartPreapprovalResult.BadRequest(
                "client_amount_forbidden",
                "El monto del plan lo define el servidor. No envíes amount, planCode ni preapprovalPlanId.");
        }


        if (!TryResolveBackUrl(request.ReturnUrl, out var backUrl, out var backUrlError))
            return backUrlError!;






        if (await RequireCompleteReceptorAsync(storeId, cancellationToken) is { } receptorBlocked)
            return receptorBlocked;


        var gate = await _unitOfWork.ExecuteInTransactionAsync(
            ct => AssessStartAsync(storeId, ct),
            cancellationToken);
        if (gate.EarlyExit is not null)
            return gate.EarlyExit;

        PlatformPreapprovalCreateResult created;
        try
        {
            created = await _platformMp.CreatePreapprovalAsync(
                new PlatformPreapprovalCreateRequest(
                    ExternalReference: gate.ExternalReference!,
                    AmountArs: gate.AmountArs,
                    Currency: "ARS",
                    Reason: gate.Reason!,
                    PayerEmail: null,
                    BackUrl: backUrl,
                    IdempotencyKey: gate.IdempotencyKey!),
                cancellationToken);
        }
        catch (PlatformMercadoPagoUpstreamException ex) when (ex.RateLimited)
        {
            return new StartPreapprovalResult.UpstreamUnavailable(
                "mp_rate_limited",
                "Mercado Pago está limitando pedidos. Probá de nuevo en unos minutos.");
        }
        catch (PlatformMercadoPagoUpstreamException)
        {
            return new StartPreapprovalResult.UpstreamUnavailable(
                "mp_upstream_unavailable",
                "Mercado Pago no respondió correctamente. Probá de nuevo en unos minutos.");
        }
        catch (PlatformMercadoPagoRequestException)
        {
            return new StartPreapprovalResult.BadRequest(
                "mp_preapproval_rejected",
                "Mercado Pago rechazó el alta del medio de pago. Revisá la configuración e intentá de nuevo.");
        }

        if (string.IsNullOrWhiteSpace(created.InitPoint))
        {
            return new StartPreapprovalResult.BadRequest(
                "preapproval_missing_init_point",
                "Mercado Pago no devolvió un enlace de autorización. Probá de nuevo en unos minutos.");
        }

        if (!MercadoPagoInitPointValidator.IsAllowedInitPoint(created.InitPoint))
        {
            return new StartPreapprovalResult.BadRequest(
                "init_point_forbidden",
                "Mercado Pago devolvió un enlace de checkout no permitido.");
        }

        return await _unitOfWork.ExecuteInTransactionAsync(
            ct => LinkCreatedPreapprovalAsync(storeId, created, ct),
            cancellationToken);
    }

    private async Task<StartGate> AssessStartAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var sub = await _subscriptions.GetTrackedByStoreIdForUpdateAsync(storeId, cancellationToken);
        if (sub is null)
        {
            return StartGate.Exit(new StartPreapprovalResult.NotFound("No hay una suscripción para esta tienda."));
        }

        var now = _time.GetUtcNow().UtcDateTime;






        if (sub.Status is SubscriptionStatus.Trial && sub.TrialEndsAt > now)
        {
            return StartGate.Exit(new StartPreapprovalResult.Conflict(
                "trial_active",
                $"Tu prueba gratuita termina el {sub.TrialEndsAt:yyyy-MM-dd}. "
                + "Vas a poder configurar el medio de pago de la suscripción a partir de esa fecha."));
        }

        var isResubscribe = false;
        if (sub.Status is SubscriptionStatus.Cancelled or SubscriptionStatus.Suspended)
        {
            isResubscribe = true;
            var cleared = sub.ClearMpPreapprovalForResubscribe(now);
            if (cleared is not null)
                await _subscriptions.AddEventAsync(cleared, cancellationToken);
            if (sub.Status is SubscriptionStatus.Cancelled or SubscriptionStatus.Suspended)
                sub.EnterAwaitingPaymentMethodBillingOnly(now);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (!string.IsNullOrEmpty(sub.MpPreapprovalId))
        {
            return StartGate.Exit(new StartPreapprovalResult.Conflict(
                "preapproval_already_linked",
                "Esta tienda ya tiene un medio de pago de suscripción vinculado."));
        }

        var plan = await _plans.GetByIdAsync(sub.PlanId, cancellationToken);
        if (plan is null)
            return StartGate.Exit(new StartPreapprovalResult.NotFound("No se encontró el plan de la suscripción."));

        if (!string.Equals(plan.Currency, "ARS", StringComparison.Ordinal))
        {
            return StartGate.Exit(new StartPreapprovalResult.BadRequest(
                "plan_currency_unsupported",
                "Solo se admiten planes en ARS."));
        }

        var idempotencyKey = isResubscribe
            ? $"preapproval:{sub.ExternalReference}:rs:{now:yyyyMMddHHmmssfff}"
            : $"preapproval:{sub.ExternalReference}";

        return new StartGate(
            EarlyExit: null,
            ExternalReference: sub.ExternalReference,
            AmountArs: plan.AmountArs,
            Reason: $"ArggonStores — {plan.DisplayName}",
            IdempotencyKey: idempotencyKey);
    }

    private async Task<StartPreapprovalResult> LinkCreatedPreapprovalAsync(
        Guid storeId,
        PlatformPreapprovalCreateResult created,
        CancellationToken cancellationToken)
    {
        var sub = await _subscriptions.GetTrackedByStoreIdForUpdateAsync(storeId, cancellationToken);
        if (sub is null)
            return new StartPreapprovalResult.NotFound("No hay una suscripción para esta tienda.");

        if (!string.IsNullOrEmpty(sub.MpPreapprovalId)
            && !string.Equals(sub.MpPreapprovalId, created.PreapprovalId, StringComparison.Ordinal))
        {
            return new StartPreapprovalResult.Conflict(
                "preapproval_already_linked",
                "Esta tienda ya tiene un medio de pago de suscripción vinculado.");
        }

        var now = _time.GetUtcNow().UtcDateTime;
        try
        {
            if (string.IsNullOrEmpty(sub.MpPreapprovalId))
                sub.LinkMpPreapproval(created.PreapprovalId, now);
        }
        catch (DomainValidationException ex)
        {
            return new StartPreapprovalResult.Conflict("preapproval_already_linked", ex.Message);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new StartPreapprovalResult.Ok(new StartPreapprovalResponseDto
        {
            InitPoint = created.InitPoint,
            PreapprovalId = created.PreapprovalId,
        });
    }

    private readonly record struct StartGate(
        StartPreapprovalResult? EarlyExit,
        string? ExternalReference,
        decimal AmountArs,
        string? Reason,
        string? IdempotencyKey)
    {
        public static StartGate Exit(StartPreapprovalResult result) =>
            new(EarlyExit: result, ExternalReference: null, AmountArs: 0m, Reason: null, IdempotencyKey: null);
    }









    private async Task<StartPreapprovalResult?> RequireCompleteReceptorAsync(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var profile = await _receptors.GetAsync(storeId, cancellationToken);
        var catalog = await _receptorConditions.GetAsync(cancellationToken);
        if (ReceptorInvoiceReceiverResolver.IsComplete(profile, catalog, _receptorOptions.CurrentValue))
            return null;

        return new StartPreapprovalResult.Conflict(
            ReceptorIncompleteCode,
            "Antes de configurar el medio de pago necesitamos los datos para tu factura: condición frente "
            + "al IVA, CUIT o DNI y nombre o razón social. Cargalos en Mi suscripción → Datos para tu "
            + "factura. Si ya los cargaste, probá de nuevo en unos minutos.");
    }






    private bool TryResolveBackUrl(string? returnUrl, out string? backUrl, out StartPreapprovalResult? error)
    {
        backUrl = null;
        error = null;
        if (string.IsNullOrWhiteSpace(returnUrl))
            return true;

        if (!Uri.TryCreate(returnUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http")
            || string.IsNullOrEmpty(uri.Host))
        {
            error = new StartPreapprovalResult.BadRequest(
                "return_url_forbidden",
                "returnUrl debe ser una URL absoluta http(s) con un origen permitido.");
            return false;
        }


        if (uri.Scheme == "http" && !_cors.AllowAnyOrigin)
        {
            error = new StartPreapprovalResult.BadRequest(
                "return_url_forbidden",
                "returnUrl debe usar https.");
            return false;
        }

        var origin = NormalizeOrigin(uri.GetLeftPart(UriPartial.Authority));
        var allowed = (_cors.AllowedOrigins ?? Array.Empty<string>())
            .Where(static o => !string.IsNullOrWhiteSpace(o))
            .Select(NormalizeOrigin)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (allowed.Count > 0)
        {
            if (!allowed.Contains(origin))
            {
                error = new StartPreapprovalResult.BadRequest(
                    "return_url_forbidden",
                    "returnUrl no está en la lista de orígenes permitidos.");
                return false;
            }
        }
        else if (!_cors.AllowAnyOrigin)
        {
            error = new StartPreapprovalResult.BadRequest(
                "return_url_forbidden",
                "returnUrl no está permitido: no hay orígenes Cors configurados.");
            return false;
        }


        var builder = new UriBuilder(uri) { Fragment = string.Empty };
        backUrl = builder.Uri.AbsoluteUri;
        return true;
    }

    private static string NormalizeOrigin(string origin) => origin.TrimEnd('/');

    private static bool HasForbiddenClientFields(StartPreapprovalRequest request)
    {
        if (request.ExtensionData is null || request.ExtensionData.Count == 0)
            return false;
        foreach (var key in request.ExtensionData.Keys)
        {
            if (ForbiddenClientFields.Contains(key))
                return true;
        }
        return false;
    }
}
