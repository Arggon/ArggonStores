using ArggonStores.Shared.Billing;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Scoped holder of the receptor profile. In WASM, Scoped lives for the app lifetime, so this
/// instance is reset when <see cref="IAuthState"/> changes store or authentication (B1).
/// </summary>
public sealed class ReceptorBillingState : IReceptorBillingState, IDisposable
{
    private readonly IReceptorBillingClient _client;
    private readonly IAuthState _auth;
    private Task? _profileLoad;
    private string? _boundStoreId;
    private bool _boundAuthenticated;
    private int _generation;

    public ReceptorBillingState(IReceptorBillingClient client, IAuthState auth)
    {
        _client = client;
        _auth = auth;
        _boundStoreId = auth.StoreId;
        _boundAuthenticated = auth.IsAuthenticated;
        _auth.OnChange += OnAuthChanged;
    }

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
        ResetIfAuthScopeChanged();
        if (ProfileStatus is not null && ProfileStatus != ReceptorLoadStatus.Error)
            return Task.CompletedTask;
        return _profileLoad ??= LoadProfileCoreAsync(ct);
    }

    public Task ReloadProfileAsync(CancellationToken ct = default)
    {
        ResetIfAuthScopeChanged();
        _profileLoad = LoadProfileCoreAsync(ct);
        return _profileLoad;
    }

    public async Task LoadOptionsAsync(CancellationToken ct = default)
    {
        ResetIfAuthScopeChanged();
        if (OptionsLoading)
            return;
        var gen = _generation;
        OptionsLoading = true;
        Notify();
        try
        {
            var result = await _client.GetOptionsAsync(ct);
            if (gen != _generation)
                return;
            OptionsStatus = result.Status;
            Options = result.Value;
        }
        finally
        {
            // A stale generation must not clear the new session's loading flag.
            if (gen == _generation)
            {
                OptionsLoading = false;
                Notify();
            }
        }
    }

    public async Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default)
    {
        ResetIfAuthScopeChanged();
        var gen = _generation;
        var hadFailure = HasPendingFailure || SavedAfterFailure;
        var outcome = await _client.SaveAsync(request, ct);
        if (gen != _generation)
            return outcome;
        if (outcome is { Status: ReceptorSaveStatus.Ok, Profile: { } saved })
        {
            Profile = saved;
            ProfileStatus = ReceptorLoadStatus.Ok;
            SavedAfterFailure = hadFailure && saved.IsComplete;
            Notify();
        }
        return outcome;
    }

    public void Dispose()
    {
        _auth.OnChange -= OnAuthChanged;
    }

    private void OnAuthChanged()
    {
        if (!AuthScopeChanged())
            return;
        ClearCachedState();
        Notify();
    }

    private void ResetIfAuthScopeChanged()
    {
        if (!AuthScopeChanged())
            return;
        ClearCachedState();
        Notify();
    }

    private bool AuthScopeChanged() =>
        _auth.IsAuthenticated != _boundAuthenticated
        || !string.Equals(_auth.StoreId, _boundStoreId, StringComparison.Ordinal);

    private void ClearCachedState()
    {
        _generation++;
        _profileLoad = null;
        ProfileStatus = null;
        Profile = null;
        ProfileLoading = false;
        OptionsStatus = null;
        Options = null;
        OptionsLoading = false;
        SavedAfterFailure = false;
        _boundStoreId = _auth.StoreId;
        _boundAuthenticated = _auth.IsAuthenticated;
    }

    private async Task LoadProfileCoreAsync(CancellationToken ct)
    {
        var gen = _generation;
        ProfileLoading = true;
        Notify();
        try
        {
            var result = await _client.GetProfileAsync(ct);
            if (gen != _generation)
                return;
            ProfileStatus = result.Status;
            Profile = result.Value;
        }
        finally
        {
            if (gen == _generation)
            {
                ProfileLoading = false;
                if (ProfileStatus == ReceptorLoadStatus.Error)
                    _profileLoad = null;
                Notify();
            }
        }
    }

    private void Notify() => Changed?.Invoke();
}
