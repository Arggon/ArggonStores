using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;





public interface IReceptorBillingState
{
    ReceptorLoadStatus? ProfileStatus { get; }
    ReceptorProfileDto? Profile { get; }
    bool ProfileLoading { get; }

    ReceptorLoadStatus? OptionsStatus { get; }
    ReceptorConditionOptionsDto? Options { get; }
    bool OptionsLoading { get; }


    bool SavedAfterFailure { get; }


    bool IsComplete { get; }


    bool HasPendingFailure { get; }

    event Action? Changed;


    Task EnsureProfileAsync(CancellationToken ct = default);

    Task ReloadProfileAsync(CancellationToken ct = default);


    Task LoadOptionsAsync(CancellationToken ct = default);

    Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default);
}
