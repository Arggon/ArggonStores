// task-bound-debounce-seam-await-under-load — root-cause fix for
// bug-webtests-parallel-stall-under-load (PR #467). Every await of the
// SearchDebounceTaskForTests seam goes through this bound so a starvation-
// suspended await FAILS the test instead of hanging the whole runner forever.
using Xunit.Sdk;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Bounds the await of the <c>SearchDebounceTaskForTests</c> test seam
/// (Storefront, SalesHistory, Inventory). The seam's Task.Delay continuation
/// resumes on the thread pool, so machine-wide CPU starvation can suspend the
/// test's await indefinitely: the stall investigation (PR #467) captured two
/// independent full-runner hangs with exactly that signature — a single test
/// in flight, every runner thread blocked, thread pool idle, and the seam
/// await never resumed. Awaiting through <see cref="AwaitSeam"/> turns that
/// formerly infinite hang into a test failure with a actionable message.
/// </summary>
public static class DebounceSeamAwait
{
    /// <summary>
    /// Generous upper bound, only reachable under starvation: the tests advance
    /// the FakeTimeProvider before awaiting, so on the happy path the debounce
    /// completes in microseconds of awaited work. If it ever trips, rerun with
    /// the opt-in concurrent-local.runsettings (blame hang dump + session
    /// timeout) to isolate — before this helper the same condition hung the
    /// run forever.
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Awaits the debounce seam task with a hard timeout. Fails the test when
    /// the seam was never scheduled (null — a keystroke must schedule the
    /// debounce first) or when it did not complete within the bound. Returns
    /// the (completed) seam task so callers can keep asserting on it.
    /// </summary>
    public static async Task<Task> AwaitSeam(this Task? seam, TimeSpan? timeout = null)
    {
        if (seam is null)
        {
            throw FailException.ForFailure(
                "SearchDebounceTaskForTests was null: the debounced search was never scheduled. " +
                "The keystroke under test must run before awaiting the seam " +
                "(task-bound-debounce-seam-await-under-load).");
        }

        var bound = timeout ?? DefaultTimeout;
        try
        {
            await seam.WaitAsync(bound);
        }
        catch (TimeoutException)
        {
            throw FailException.ForFailure(
                $"The debounce test seam did not complete within {bound.TotalSeconds:0}s. This is the " +
                "starvation-suspended await that used to hang the whole runner forever " +
                "(bug-webtests-parallel-stall-under-load, fixed by task-bound-debounce-seam-await-under-load). " +
                "Rerun with concurrent-local.runsettings to isolate and capture a blame hang dump.");
        }

        return seam;
    }
}
