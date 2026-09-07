namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for a centralized, app-wide toast notification service (OpenSpec
/// add-storefront-cart-add-feedback-and-sync-status, design D1/D2). Headless:
/// it only holds the current toast message and raises <see cref="OnChange"/>; a
/// single toast host renders it with the existing <c>Toast.razor</c> component.
/// </summary>
public interface IToastService
{
    /// <summary>The currently visible toast, or null when nothing is shown.</summary>
    ToastMessage? Current { get; }
    /// <summary>Raised whenever the current toast changes — shown, replaced, or dismissed.</summary>
    event Action? OnChange;
    /// <summary>
    /// Shows a toast, replacing any currently visible one (single-active-toast
    /// policy, design D5), and schedules its auto-dismiss after
    /// <paramref name="durationMs"/>.
    /// </summary>
    void Show(string message, ToastType type = ToastType.Info, int durationMs = 3000);
    /// <summary>Dismisses the current toast (if any) immediately.</summary>
    void Dismiss();
}
