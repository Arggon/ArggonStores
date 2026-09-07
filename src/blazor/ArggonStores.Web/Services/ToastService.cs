using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

/// <summary>
/// Event-based toast state container (OpenSpec add-storefront-cart-add-feedback-
/// and-sync-status, design D1/D2). Keeps at most one active toast: a new Show
/// replaces the current message and restarts its auto-dismiss timer.
/// <see cref="IToastService.OnChange"/> fires on show, replacement, and dismiss
/// so the host can render the message and clear its live region.
/// </summary>
public sealed class ToastService : IToastService
{
    private readonly TimeProvider _timeProvider;
    private ITimer? _dismissTimer;
    private long _sequence;

    public ToastMessage? Current { get; private set; }

    public event Action? OnChange;

    public ToastService(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void Show(string message, ToastType type = ToastType.Info, int durationMs = 3000)
    {
        Current = new ToastMessage(message, type, durationMs, Interlocked.Increment(ref _sequence));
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
