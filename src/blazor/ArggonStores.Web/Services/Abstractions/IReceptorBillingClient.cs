using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;





public interface IReceptorBillingClient
{

    Task<ReceptorLoad<ReceptorProfileDto>> GetProfileAsync(CancellationToken ct = default);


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


public sealed record ReceptorSaveOutcome(
    ReceptorSaveStatus Status,
    ReceptorProfileDto? Profile = null,
    IReadOnlyDictionary<string, string>? FieldErrors = null);
