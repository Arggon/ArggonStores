using ArggonStores.Shared.Billing;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Scoped holder of the receptor profile + condition options so Mi suscripción (section, stepper,
/// fail-closed callout) and ManagerLayout (banner) read one copy (task-974-receptor-doc-required).
/// </summary>
public interface IReceptorBillingState
{
    ReceptorLoadStatus? ProfileStatus { get; }
    ReceptorProfileDto? Profile { get; }
    bool ProfileLoading { get; }

    ReceptorLoadStatus? OptionsStatus { get; }
    ReceptorConditionOptionsDto? Options { get; }
    bool OptionsLoading { get; }

    /// <summary>A save succeeded in this session while the store had a pending receptor failure (R-16 / R-16-alt).</summary>
    bool SavedAfterFailure { get; }

    /// <summary>Server <c>isComplete</c> of the loaded profile. Payment step 2 unlocks only on this.</summary>
    bool IsComplete { get; }

    /// <summary>Fail-closed state for the callout and the layout banner.</summary>
    bool HasPendingFailure { get; }

    event Action? Changed;

    /// <summary>Loads the profile once per scope (no-op when already loaded or in flight).</summary>
    Task EnsureProfileAsync(CancellationToken ct = default);

    Task ReloadProfileAsync(CancellationToken ct = default);

    /// <summary>(Re)loads only the condition options (AC-20 retry).</summary>
    Task LoadOptionsAsync(CancellationToken ct = default);

    Task<ReceptorSaveOutcome> SaveAsync(UpdateReceptorProfileRequest request, CancellationToken ct = default);
}
