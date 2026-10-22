using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
    private readonly ILogger _logger;
    private ITimer? _dismissTimer;
    private long _sequence;
    private long _timerStartedTicks;
    private int _remainingMs;
    private bool _paused;

    /// <summary>Minimum time (ms) a resumed toast stays up after the pause ends.</summary>
    public const int MinResumeMs = 1000;

    public ToastMessage? Current { get; private set; }

    public event Action? OnChange;

    // Logger is optional so existing composition/tests without DI keep working;
    // subscriber faults then fall back to a null logger (isolation still holds).
    public ToastService(TimeProvider? timeProvider = null, ILogger? logger = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Shows a toast, replacing any currently visible one. A positive
    /// <paramref name="durationMs"/> is clamped to
    /// [<see cref="MinAutoDismissMs"/>, <see cref="MaxAutoDismissMs"/>] before
    /// the auto-dismiss timer is scheduled. Zero or negative keeps the toast
    /// persistent (no timer): it closes only through explicit dismissal.
    /// </summary>
    public void Show(string message, ToastType type = ToastType.Info, int durationMs = 5000)
    {
        Current = new ToastMessage(message, type, Interlocked.Increment(ref _sequence));
        if (durationMs > 0)
        {
            durationMs = Math.Clamp(durationMs, MinAutoDismissMs, MaxAutoDismissMs);
        }

        if (_paused && durationMs > 0)
        {
            // A replacement while the user hovers/focuses the toast stays held
            // (with its full duration) until the hold ends; the host passes
            // IsAutoDismissPaused to the new component so both sides agree.
            _dismissTimer?.Dispose();
            _dismissTimer = null;
            _remainingMs = durationMs;
        }
        else
        {
            RestartDismissTimer(durationMs);
        }
        NotifyStateChanged();
    }

    public void Dismiss()
    {
        if (Current is null)
        {
            return;
        }

        _dismissTimer?.Dispose();
        _dismissTimer = null;
        _paused = false;
        _remainingMs = 0;
        Current = null;
        NotifyStateChanged();
    }

    // Error isolation (spec state-container-error-isolation-105): a throwing
    // subscriber must not break co-subscribers or propagate to the mutator.
    private void NotifyStateChanged() => GuardedOnChange.Invoke(OnChange, _logger, nameof(ToastService));

    public bool IsCurrent(ToastMessage toast) => Current?.Sequence == toast.Sequence;

    public bool IsAutoDismissPaused => _paused;

    public void PauseAutoDismiss()
    {
        if (Current is null || _paused || _dismissTimer is null)
        {
            return;
        }

        _dismissTimer.Dispose();
        _dismissTimer = null;
        _remainingMs -= (int)_timeProvider.GetElapsedTime(_timerStartedTicks).TotalMilliseconds;
        _paused = true;
    }

    public void ResumeAutoDismiss()
    {
        if (Current is null || !_paused)
        {
            return;
        }

        _paused = false;
        RestartDismissTimer(Math.Max(_remainingMs, MinResumeMs));
    }

    private void RestartDismissTimer(int durationMs)
    {
        _dismissTimer?.Dispose();
        _paused = false;
        _remainingMs = durationMs;
        _timerStartedTicks = _timeProvider.GetTimestamp();
        if (durationMs <= 0)
        {
            _dismissTimer = null;
            return;
        }

        _dismissTimer = _timeProvider.CreateTimer(
            _ => Dismiss(), null, TimeSpan.FromMilliseconds(durationMs), Timeout.InfiniteTimeSpan);
    }
}
