using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing;

/// <summary>
/// Body for <c>POST /api/billing/preapproval/start</c>. Only <see cref="ReturnUrl"/> is allowed;
/// client amount / plan / preapprovalPlanId are rejected (T-mp-1).
/// </summary>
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

    private readonly BillingOptions _billing;
    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly ISubscriptionPlanRepository _plans;
    private readonly IPlatformMercadoPagoClient _platformMp;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _time;

    public StartPreapprovalHandler(
        IOptions<BillingOptions> billing,
        IStoreSubscriptionRepository subscriptions,
        ISubscriptionPlanRepository plans,
        IPlatformMercadoPagoClient platformMp,
        IUnitOfWork unitOfWork,
        TimeProvider time)
    {
        _billing = billing.Value;
        _subscriptions = subscriptions;
        _plans = plans;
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

        var sub = await _subscriptions.GetTrackedByStoreIdAsync(storeId, cancellationToken);
        if (sub is null)
            return new StartPreapprovalResult.NotFound("No hay una suscripción para esta tienda.");

        // Active (or any status) with an existing preapproval → 409 (design §5.2 default).
        if (!string.IsNullOrEmpty(sub.MpPreapprovalId))
        {
            return new StartPreapprovalResult.Conflict(
                "preapproval_already_linked",
                "Esta tienda ya tiene un medio de pago de suscripción vinculado.");
        }

        // Cancelled must re-enter Awaiting/BillingOnly before starting a new preapproval
        // so gap clocks / access stay coherent (design §8).
        if (sub.Status == SubscriptionStatus.Cancelled)
        {
            sub.EnterAwaitingPaymentMethodBillingOnly(_time.GetUtcNow().UtcDateTime);
        }

        var plan = await _plans.GetByIdAsync(sub.PlanId, cancellationToken);
        if (plan is null)
            return new StartPreapprovalResult.NotFound("No se encontró el plan de la suscripción.");

        if (!string.Equals(plan.Currency, "ARS", StringComparison.Ordinal))
        {
            return new StartPreapprovalResult.BadRequest(
                "plan_currency_unsupported",
                "Solo se admiten planes en ARS.");
        }

        var created = await _platformMp.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                ExternalReference: sub.ExternalReference,
                AmountArs: plan.AmountArs,
                Currency: "ARS",
                Reason: $"ArggonStores — {plan.DisplayName}",
                PayerEmail: null,
                BackUrl: string.IsNullOrWhiteSpace(request.ReturnUrl) ? null : request.ReturnUrl.Trim()),
            cancellationToken);

        if (string.IsNullOrWhiteSpace(created.InitPoint))
        {
            return new StartPreapprovalResult.BadRequest(
                "preapproval_missing_init_point",
                "Mercado Pago no devolvió un enlace de autorización. Probá de nuevo en unos minutos.");
        }

        var now = _time.GetUtcNow().UtcDateTime;
        try
        {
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
