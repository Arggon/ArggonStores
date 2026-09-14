using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Event-based toast state container (OpenSpec add-storefront-cart-add-feedback-
/// and-sync-status, design D1/D2). Keeps at most one active toast: a new Show
/// replaces the current message and restarts its auto-dismiss timer.
/// <see cref="IToastService.OnChange"/> fires on show, replacement, and dismiss
/// so the host can render or remove the toast, whose element is the single
/// live-channel announcer for the message.
/// </summary>
public sealed class ToastService : IToastService
{
    /// <summary>Lower bound (ms) applied to positive auto-dismiss durations.</summary>
    public const int MinAutoDismissMs = 2000;

    /// <summary>Upper bound (ms) applied to positive auto-dismiss durations.</summary>
    public const int MaxAutoDismissMs = 10000;

    private readonly TimeProvider _timeProvider;
    private ITimer? _dismissTimer;
    private long _sequence;

    public ToastMessage? Current { get; private set; }

    public event Action? OnChange;

    public ToastService(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Shows a toast, replacing any currently visible one. A positive
    /// <paramref name="durationMs"/> is clamped to
    /// [<see cref="MinAutoDismissMs"/>, <see cref="MaxAutoDismissMs"/>] before
    /// the auto-dismiss timer is scheduled. Zero or negative keeps the toast
    /// persistent (no timer): it closes only through explicit dismissal.
    /// </summary>
    public void Show(string message, ToastType type = ToastType.Info, int durationMs = 3000)
    {
        Current = new ToastMessage(message, type, Interlocked.Increment(ref _sequence));
        if (durationMs > 0)
        {
            durationMs = Math.Clamp(durationMs, MinAutoDismissMs, MaxAutoDismissMs);
        }
        RestartDismissTimer(durationMs);
        OnChange?.Invoke();
    }

    public void Dismiss()
    {
        if (Current is null)
        {
            return;
        }

        _dismissTimer?.Dispose();
        _dismissTimer = null;
        Current = null;
        OnChange?.Invoke();
    }

    public bool IsCurrent(ToastMessage toast) => Current?.Sequence == toast.Sequence;

    private void RestartDismissTimer(int durationMs)
    {
        _dismissTimer?.Dispose();
        if (durationMs <= 0)
        {
            _dismissTimer = null;
            return;
        }

        _dismissTimer = _timeProvider.CreateTimer(
            _ => Dismiss(), null, TimeSpan.FromMilliseconds(durationMs), Timeout.InfiniteTimeSpan);
    }
}
