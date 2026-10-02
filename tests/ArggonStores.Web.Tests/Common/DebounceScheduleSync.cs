// bug-webtests-full-suite-flakes-under-load — keystroke-delivery synchronization for
// FakeTimeProvider-driven debounce tests.
//
// bUnit delivers @bind:after / @oninput handlers through the renderer's
// synchronization context; when that context's queue is busy (full-suite parallel
// load), the handler is POSTED and runs on a thread-pool thread LATER. The sync
// Input() call returns as soon as the event is dispatched, not when the handler
// ran — so under load a debounce test can advance the fake clock BEFORE the
// keystroke's Schedule() assigned the pending delay. Live evidence (full dump of a
// stalled SalesHistoryPageTest run): the stranded debounce waiter had
// ScheduledOn=fake-now 500ms / WakeupTime=1000ms while the test had only advanced
// to 800ms — the third keystroke's Schedule ran after the test's third Advance, so
// the quiet period could never elapse within the test's advances and the seam
// await stalled out its bound. In isolation the queue is quiescent, the handler
// runs inline, and the arithmetic holds — hence "passes in isolation".
//
// ScheduleWithDeliveryAsync closes that window: it runs the keystroke, then polls
// the component's seam reference (Schedule assigns it synchronously inside the
// handler, before Task.Delay can yield) until it changes from the previously known
// task. A changed reference therefore proves the handler — and the debounce
// scheduling — completed before the test touches the fake clock again, making the
// quiet-period advance arithmetic deterministic regardless of machine load.
using System.Diagnostics;

namespace ArggonStores.Web.Tests.Common;

public static class DebounceScheduleSync
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Runs <paramref name="keystroke"/> and waits until the component's debounce
    /// seam (<paramref name="seam"/>) changes from <paramref name="known"/> — i.e.
    /// the keystroke handler was delivered and scheduled a new pending delay.
    /// Returns the new seam task (for the next round or for AwaitSeam).
    /// </summary>
    public static async Task<Task> ScheduleWithDeliveryAsync(
        Action keystroke,
        Func<Task?> seam,
        Task? known,
        TimeSpan? timeout = null,
        string? description = null)
    {
        keystroke();

        var bound = timeout ?? DefaultTimeout;
        var stopwatch = Stopwatch.StartNew();
        while (ReferenceEquals(seam(), known))
        {
            if (stopwatch.Elapsed >= bound)
            {
                throw new TimeoutException(
                    $"The keystroke handler was not delivered within {bound.TotalSeconds:0}s: "
                    + (description ?? "the debounce seam was never rescheduled."));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
        }

        return seam()!;
    }
}
