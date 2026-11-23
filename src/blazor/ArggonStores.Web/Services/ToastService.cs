using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Web.Services;









public sealed class ToastService : IToastService
{

    public const int MinAutoDismissMs = 2000;


    public const int MaxAutoDismissMs = 10000;

    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private ITimer? _dismissTimer;
    private long _sequence;
    private long _timerStartedTicks;
    private int _remainingMs;
    private bool _paused;


    public const int MinResumeMs = 1000;

    public ToastMessage? Current { get; private set; }

    public event Action? OnChange;



    public ToastService(TimeProvider? timeProvider = null, ILogger? logger = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger.Instance;
    }








    public void Show(string message, ToastType type = ToastType.Info, int durationMs = 5000)
    {
        Current = new ToastMessage(message, type, Interlocked.Increment(ref _sequence));
        if (durationMs > 0)
        {
            durationMs = Math.Clamp(durationMs, MinAutoDismissMs, MaxAutoDismissMs);
        }

        if (_paused && durationMs > 0)
        {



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
