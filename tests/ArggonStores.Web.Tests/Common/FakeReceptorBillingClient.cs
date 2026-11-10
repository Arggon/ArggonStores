using ArggonStores.Shared.Billing;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Scriptable receptor API double (task-974-receptor-doc-required). Defaults to a complete
/// profile so pages that are not about the receptor keep their payment CTA unlocked.
/// Fixture keys/labels are TEST data — Web code never hard-codes them (AC-2).
/// </summary>
public sealed class FakeReceptorBillingClient : IReceptorBillingClient
{
    public Func<ReceptorLoad<ReceptorProfileDto>> Profile { get; set; } = () => ReceptorLoad<ReceptorProfileDto>.Ok(CompleteProfile());
    public Func<ReceptorLoad<ReceptorConditionOptionsDto>> Options { get; set; } = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(FourOptions());
    public Func<UpdateReceptorProfileRequest, ReceptorSaveOutcome>? Save { get; set; }

    /// <summary>When set, GET options awaits this (AC-19 loading state).</summary>
    public TaskCompletionSource? OptionsGate { get; set; }

    /// <summary>When set, PUT awaits this (AC-8 saving state).</summary>
    public TaskCompletionSource? SaveGate { get; set; }

    public int ProfileCalls { get; private set; }
    public int OptionsCalls { get; private set; }
    public List<UpdateReceptorProfileRequest> Saves { get; } = [];

    public Task<ReceptorLoad<ReceptorProfileDto>> GetProfileAsync(CancellationToken ct = default)
    {
        ProfileCalls++;
        return Task.FromResult(Profile());
    }

    public async Task<ReceptorLoad<ReceptorConditionOptionsDto>> GetOptionsAsync(CancellationToken ct = default)
    {
        OptionsCalls++;
        if (OptionsGate is { } gate)
            await gate.Task;
        return Options();
    }

    public async Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default)
    {
        Saves.Add(request);
        if (SaveGate is { } gate)
            await gate.Task;
        if (Save is not null)
            return Save(request);
        var option = Options().Value?.Options.FirstOrDefault(o => o.Key == request.Condition);
        return new ReceptorSaveOutcome(ReceptorSaveStatus.Ok, new ReceptorProfileDto
        {
            Condition = request.Condition,
            ConditionLabel = option?.Label,
            DocTipoLabel = option?.DocTipoLabel,
            DocNro = request.DocNro,
            Name = request.Name,
            IsComplete = true,
            DefaultCondition = "ConsumidorFinal",
            Version = request.Version + 1,
            HasPendingReceptorFailure = false,
            ReceptorRequeueEnabled = Profile().Value?.ReceptorRequeueEnabled ?? false,
        });
    }

    public static ReceptorConditionOptionsDto FourOptions(string? defaultCondition = "ConsumidorFinal", int min = 7, int max = 8) => new()
    {
        Options =
        [
            new ReceptorConditionOptionDto { Key = "Monotributo", Label = "Responsable Monotributo", DocTipoLabel = "CUIT" },
            new ReceptorConditionOptionDto { Key = "ResponsableInscripto", Label = "IVA Responsable Inscripto", DocTipoLabel = "CUIT" },
            new ReceptorConditionOptionDto { Key = "Exento", Label = "IVA Sujeto Exento", DocTipoLabel = "CUIT" },
            new ReceptorConditionOptionDto { Key = "ConsumidorFinal", Label = "Consumidor final", DocTipoLabel = "DNI" },
        ],
        DefaultCondition = defaultCondition,
        Dni = new ReceptorDniRulesDto { MinDigits = min, MaxDigits = max },
        Source = "seed",
    };

    public static ReceptorProfileDto EmptyProfile(ReceptorPrefillDto? prefill = null, bool failure = false, bool requeue = false) => new()
    {
        IsComplete = false,
        DefaultCondition = "ConsumidorFinal",
        Prefill = prefill,
        Version = 0,
        HasPendingReceptorFailure = failure,
        ReceptorRequeueEnabled = requeue,
    };

    public static ReceptorProfileDto CompleteProfile(bool failure = false, bool requeue = false) => new()
    {
        Condition = "Monotributo",
        ConditionLabel = "Responsable Monotributo",
        DocTipoLabel = "CUIT",
        DocNro = "20123456786",
        Name = "Kiosco SA",
        IsComplete = true,
        DefaultCondition = "ConsumidorFinal",
        Version = 1,
        HasPendingReceptorFailure = failure,
        ReceptorRequeueEnabled = requeue,
    };
}

public static class ReceptorTestServices
{
    public static FakeReceptorBillingClient AddReceptorBillingFakes(this IServiceCollection services, FakeReceptorBillingClient? client = null)
    {
        client ??= new FakeReceptorBillingClient();
        services.AddSingleton<IReceptorBillingClient>(client);
        services.AddSingleton<IReceptorBillingState, ReceptorBillingState>();
        if (!services.Any(d => d.ServiceType == typeof(IToastService)))
            services.AddSingleton<IToastService, ToastService>();
        return client;
    }
}
