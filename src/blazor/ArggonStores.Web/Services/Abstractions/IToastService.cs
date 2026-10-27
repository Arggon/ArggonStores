namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for a centralized, app-wide toast notification service (OpenSpec
/// add-storefront-cart-add-feedback-and-sync-status, design D1/D2). Headless:
/// it only holds the current toast message and raises <see cref="OnChange"/>; a
/// single toast host renders it with the existing <c>Toast.razor</c> component.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="OnChange"/> may be raised from a thread-pool thread (the
/// auto-dismiss timer), not from the Blazor synchronization context: subscribers
/// must marshal UI updates (e.g. <c>InvokeAsync(StateHasChanged)</c>).
/// </para>
/// <para>
/// The service is app-global and designed for Blazor WebAssembly. Do not register
/// it as a singleton in Blazor Server — circuits would share toast state.
/// </para>
/// </remarks>
public interface IToastService
{
    /// <summary>The currently visible toast, or null when nothing is shown.</summary>
    ToastMessage? Current { get; }
    /// <summary>Raised whenever the current toast changes — shown, replaced, or dismissed.</summary>
    event Action? OnChange;
    /// <summary>
    /// Shows a toast, replacing any currently visible one (single-active-toast
    /// policy, design D5), and schedules its auto-dismiss after
    /// <paramref name="durationMs"/>. A positive duration is clamped to
    /// [<c>MinAutoDismissMs</c>, <c>MaxAutoDismissMs</c>] (2000–10000 ms)
    /// before the timer is scheduled. A <paramref name="durationMs"/> of zero or
    /// less is never clamped and means the toast is persistent: it stays visible
    /// until dismissed manually via <see cref="Dismiss"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Default duration decision (2026-09-17, task-issue-13): 5000 ms, matching
    /// the concrete toast example in
    /// <see href="https://www.w3.org/WAI/WCAG22/Understanding/timing-adjustable.html">WCAG 2.2.1 Timing Adjustable</see>
    /// so the duration itself is the primary conformance argument. The previous
    /// 3000 ms default rested on alternative means (the cart live region, the
    /// close button, and the clamped duration range). Callers passing explicit
    /// durations are unaffected.
    /// </para>
    /// </remarks>
    void Show(string message, ToastType type = ToastType.Info, int durationMs = 5000);
    /// <summary>Dismisses the current toast (if any) immediately.</summary>
    void Dismiss();
    /// <summary>
    /// Indicates whether <paramref name="toast"/> is still the currently visible
    /// toast. Lets hosts guard manual close actions so a stale close (from an
    /// instance already replaced by a newer <c>Show</c>) does not dismiss the
    /// replacement.
    /// </summary>
    bool IsCurrent(ToastMessage toast);
    /// <summary>
    /// Pauses the current toast's auto-dismiss while the user hovers or focuses it
    /// (task-toast-responsive-placement). No-op when nothing is shown or the toast
    /// is persistent.
    /// </summary>
    void PauseAutoDismiss() { }
    /// <summary>True while hover/focus holds the current toast; survives replacement by a new Show.</summary>
    bool IsAutoDismissPaused => false;
    /// <summary>Resumes a paused auto-dismiss with the remaining time (at least 1 s).</summary>
    void ResumeAutoDismiss() { }
}
