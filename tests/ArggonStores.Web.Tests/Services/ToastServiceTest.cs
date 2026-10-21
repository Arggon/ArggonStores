using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Timer-driven auto-dismiss of <see cref="ToastService"/> (OpenSpec update-
/// toast-a11y-and-cleanup, tasks 3.1/4.1), pinned with a <see cref="FakeTimeProvider"/>
/// so no real time elapses: a toast survives until exactly <c>durationMs</c>
/// has passed, a replacement restarts the timer (a stale toast must not dismiss
/// its successor), positive durations are clamped to
/// [<see cref="ToastService.MinAutoDismissMs"/>, <see cref="ToastService.MaxAutoDismissMs"/>],
/// and a non-positive duration never schedules a dismiss timer (it is never
/// clamped). Dismiss() idempotence is not exercised here; this file stays
/// on the timer path only.
/// </summary>
public class ToastServiceTest
{
    private readonly FakeTimeProvider _time = new();

    private ToastService CreateService() => new(_time);

    // The dismiss timer must fire exactly at the due time: not a tick early,
    // and not delayed past it, since the toast renders until Current is null.
    [Fact]
    public void Show_AutoDismissesToast_ExactlyWhenDurationElapses()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Producto agregado al carrito", durationMs: 3000);
        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(2999));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }

    // OnChange is the only reactivity seam (the toast host re-renders from it):
    // exactly one notification per Show and exactly one on auto-dismiss.
    // Show() without durationMs pins the DEFAULT duration: 5000 ms since
    // task-issue-13 (2026-09-17, WCAG 2.2.1 Timing Adjustable example).
    [Fact]
    public void Show_FiresOnChangeOnce_AndAutoDismissFiresItAgain()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Pago registrado con éxito");

        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(5000));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }

    // A duration above the max is clamped to MaxAutoDismissMs: the timer fires
    // at the clamp boundary, not at the requested duration. Message and type
    // are untouched — clamping only changes timing.
    [Fact]
    public void Show_WithDurationAboveMaximum_AutoDismissesAtMaxAutoDismissMs()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Producto agregado al carrito", durationMs: 30000);

        Assert.NotNull(service.Current);

        _time.Advance(TimeSpan.FromMilliseconds(ToastService.MaxAutoDismissMs - 1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }

    // A duration below the min is raised to MinAutoDismissMs (short toasts
    // stay perceivable): the timer fires at the clamp boundary, not at the
    // requested duration.
    [Fact]
    public void Show_WithDurationBelowMinimum_AutoDismissesAtMinAutoDismissMs()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Cobro en curso", durationMs: 500);

        Assert.NotNull(service.Current);

        _time.Advance(TimeSpan.FromMilliseconds(ToastService.MinAutoDismissMs - 1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        _time.Advance(TimeSpan.FromMilliseconds(1));

        Assert.Null(service.Current);
        Assert.Equal(2, onChangeCount);
    }

    // A non-positive duration is the "persistent" contract: no timer exists,
    // so even a huge clock advance leaves the toast up and fires no extra
    // OnChange beyond the one from Show itself.
    [Fact]
    public void Show_WithNonPositiveDuration_IsPersistentAndFiresNoDismissNotification()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Escaneá el QR para pagar", durationMs: 0);

        _time.Advance(TimeSpan.FromHours(1));

        Assert.NotNull(service.Current);
        Assert.Equal(1, onChangeCount);

        service.Show("Cobro en curso", durationMs: -100);

        _time.Advance(TimeSpan.FromHours(1));

        Assert.NotNull(service.Current);
        Assert.Equal("Cobro en curso", service.Current.Message);
        Assert.Equal(2, onChangeCount);
    }

    // Replacing the toast restarts the timer from zero: after 4000ms total the
    // stale A timer (due at 3000ms) must NOT have dismissed B, and B dismisses
    // on its own 3000ms schedule.
    [Fact]
    public void Show_ReplacementRestartsAutoDismissTimer_AndStaleToastDoesNotDismissSuccessor()
    {
        var service = CreateService();
        var onChangeCount = 0;
        service.OnChange += () => onChangeCount++;

        service.Show("Primer producto", durationMs: 3000);
        _time.Advance(TimeSpan.FromMilliseconds(2000));

        service.Show("Segundo producto", durationMs: 3000);
        Assert.Equal(2, onChangeCount);

        // 4000ms since A was shown, only 2000ms since B: A's stale timer is
        // already overdue, yet B must still be on screen.
        _time.Advance(TimeSpan.FromMilliseconds(2000));

        Assert.NotNull(service.Current);
        Assert.Equal("Segundo producto", service.Current.Message);
        Assert.Equal(2, onChangeCount);

        // 3000ms since the replacement: B auto-dismisses on its own schedule.
        _time.Advance(TimeSpan.FromMilliseconds(1000));

        Assert.Null(service.Current);
        Assert.Equal(3, onChangeCount);
    }

    [Fact]
    public void PauseAutoDismiss_HoldsToast_AndResumeUsesRemainingTime()
    {
        var service = new ToastService(_time);
        service.Show("Producto agregado al carrito.", durationMs: 5000);

        _time.Advance(TimeSpan.FromMilliseconds(2000));
        service.PauseAutoDismiss();
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(service.Current);

        service.ResumeAutoDismiss();
        _time.Advance(TimeSpan.FromMilliseconds(2999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }

    [Fact]
    public void ResumeAutoDismiss_FloorsRemainingTimeToOneSecond()
    {
        var service = new ToastService(_time);
        service.Show("Producto agregado al carrito.", durationMs: 2000);

        _time.Advance(TimeSpan.FromMilliseconds(1900));
        service.PauseAutoDismiss();
        service.ResumeAutoDismiss();
        _time.Advance(TimeSpan.FromMilliseconds(999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }

    [Fact]
    public void Show_WhilePaused_KeepsReplacementHeld_UntilResume()
    {
        var service = new ToastService(_time);
        service.Show("Primero", durationMs: 5000);
        service.PauseAutoDismiss();

        service.Show("Segundo", durationMs: 5000);
        Assert.True(service.IsAutoDismissPaused);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("Segundo", service.Current?.Message);

        service.ResumeAutoDismiss();
        Assert.False(service.IsAutoDismissPaused);
        _time.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.NotNull(service.Current);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Null(service.Current);
    }
}
