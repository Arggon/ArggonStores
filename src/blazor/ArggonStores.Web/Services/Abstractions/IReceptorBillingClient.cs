using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// task-974-receptor-doc-required: "Datos para tu factura" API (Designer SPEC rev 3 §8).
/// The API never sends condition IDs; Web posts only the condition <c>key</c>.
/// </summary>
public interface IReceptorBillingClient
{
    /// <summary>GET /api/billing/receptor. <see cref="ReceptorLoad.Forbidden"/> on 403, <see cref="ReceptorLoad.Unavailable"/> on 404.</summary>
    Task<ReceptorLoad<ReceptorProfileDto>> GetProfileAsync(CancellationToken ct = default);

    /// <summary>GET /api/billing/receptor/condition-options (503 → <see cref="ReceptorLoadStatus.Error"/>).</summary>
    Task<ReceptorLoad<ReceptorConditionOptionsDto>> GetOptionsAsync(CancellationToken ct = default);

    Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default);
}

public enum ReceptorLoadStatus
{
    Ok,
    Error,
    Forbidden,
    Unavailable,
}

public sealed record ReceptorLoad<T>(ReceptorLoadStatus Status, T? Value) where T : class
{
    public static ReceptorLoad<T> Ok(T value) => new(ReceptorLoadStatus.Ok, value);

    public static ReceptorLoad<T> Failed(ReceptorLoadStatus status) => new(status, null);
}

public enum ReceptorSaveStatus
{
    Ok,
    Invalid,
    Conflict,
    Error,
    Forbidden,
}

/// <summary>Result of a PUT. <see cref="FieldErrors"/> is keyed by the server field keys (<see cref="ReceptorProfileErrorFields"/>).</summary>
public sealed record ReceptorSaveOutcome(
    ReceptorSaveStatus Status,
    ReceptorProfileDto? Profile = null,
    IReadOnlyDictionary<string, string>? FieldErrors = null);
