using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Hosts the storefront page-level toast (task 3.1, spec
/// inventory-component-decomposition-056): renders the existing <see cref="Toast"/>
/// from <see cref="IToastService"/> state. Extracted from StorefrontCatalog
/// (task-split-storefront-catalog-data-plane) — the host is a self-contained view
/// slice with no catalog data coupling: it subscribes to the service itself and
/// owns the remount key and close routing.
/// </summary>
public partial class StorefrontToastHost : IDisposable
{
    [Inject]
    private IToastService ToastService { get; set; } = default!;

    // The toast's Sequence remounts Toast.razor on rapid successive adds so the
    // entrance animation restarts (design D5).
    private long toastSequence;

    protected override void OnInitialized()
    {
        ToastService.OnChange += HandleToastChanged;
    }

    private void HandleToastChanged()
    {
        if (ToastService.Current is { } toast)
        {
            toastSequence = toast.Sequence;
        }

        // The toast element itself is the single live-channel announcer (OpenSpec
        // update-toast-a11y-and-cleanup); the cart live region in StorefrontCartAside
        // announces cart state only and never mirrors this text.
        _ = InvokeAsync(StateHasChanged);
    }

    private void HandleToastClose()
    {
        // Staleness policy lives in the service: only dismiss if this instance is
        // still the current toast (a new Show may have replaced it mid-animation).
        if (ToastService.Current is { } toast && ToastService.IsCurrent(toast))
        {
            ToastService.Dismiss();
        }
    }

    // The service owns the timer for Duration="0" toasts, so hover/focus pausing
    // is forwarded to it (task-toast-responsive-placement).
    private void HandlePausedChanged(bool paused)
    {
        if (paused)
        {
            ToastService.PauseAutoDismiss();
        }
        else
        {
            ToastService.ResumeAutoDismiss();
        }
    }

    public void Dispose()
    {
        ToastService.OnChange -= HandleToastChanged;
    }
}
