using ArggonStores.Shared.Billing;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public sealed class ReceptorBillingState(IReceptorBillingClient client) : IReceptorBillingState
{
    private Task? _profileLoad;

    public ReceptorLoadStatus? ProfileStatus { get; private set; }
    public ReceptorProfileDto? Profile { get; private set; }
    public bool ProfileLoading { get; private set; }

    public ReceptorLoadStatus? OptionsStatus { get; private set; }
    public ReceptorConditionOptionsDto? Options { get; private set; }
    public bool OptionsLoading { get; private set; }

    public bool SavedAfterFailure { get; private set; }

    public bool IsComplete => Profile?.IsComplete == true;

    public bool HasPendingFailure => Profile?.HasPendingReceptorFailure == true;

    public event Action? Changed;

    public Task EnsureProfileAsync(CancellationToken ct = default)
    {
        if (ProfileStatus is not null && ProfileStatus != ReceptorLoadStatus.Error)
            return Task.CompletedTask;
        return _profileLoad ??= LoadProfileCoreAsync(ct);
    }

    public Task ReloadProfileAsync(CancellationToken ct = default)
    {
        _profileLoad = LoadProfileCoreAsync(ct);
        return _profileLoad;
    }

    public async Task LoadOptionsAsync(CancellationToken ct = default)
    {
        if (OptionsLoading)
            return;
        OptionsLoading = true;
        Notify();
        try
        {
            var result = await client.GetOptionsAsync(ct);
            OptionsStatus = result.Status;
            Options = result.Value;
        }
        finally
        {
            OptionsLoading = false;
            Notify();
        }
    }

    public async Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default)
    {
        var hadFailure = HasPendingFailure || SavedAfterFailure;
        var outcome = await client.SaveAsync(request, ct);
        if (outcome is { Status: ReceptorSaveStatus.Ok, Profile: { } saved })
        {
            Profile = saved;
            ProfileStatus = ReceptorLoadStatus.Ok;
            SavedAfterFailure = hadFailure && saved.IsComplete;
            Notify();
        }
        return outcome;
    }

    private async Task LoadProfileCoreAsync(CancellationToken ct)
    {
        ProfileLoading = true;
        Notify();
        try
        {
            var result = await client.GetProfileAsync(ct);
            ProfileStatus = result.Status;
            Profile = result.Value;
        }
        finally
        {
            ProfileLoading = false;
            if (ProfileStatus == ReceptorLoadStatus.Error)
                _profileLoad = null;
            Notify();
        }
    }

    private void Notify() => Changed?.Invoke();
}
