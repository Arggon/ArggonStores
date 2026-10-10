// Issue #260 — shared deadline-based wait helper.
// Replaces fixed Task.Delay synchronization in tests with deterministic
// polling on a condition, avoiding CI-only flakes under runner contention.
//
// bug-webtests-full-suite-flakes-under-load: the 5s default was observed timing
// out under full-suite parallel load (Orders_HardLoad_SessionRestoresLate lost a
// fetch-completion → self-render chain past 5s; repro'd repeatedly at load ~20-55,
// always green in isolation). The default is now aligned with the assembly-wide
// bUnit wait default (TestSuiteTiming): generous enough to survive scheduler
// starvation, still a hard bound. Callers that need a tighter deadline keep
// passing an explicit timeout.
namespace ArggonStores.Web.Tests.Common;

public static class WaitUntil
{
    public static async Task WaitUntilAsync(
        Func<bool> condition,
        TimeSpan? timeout = null,
        string? description = null)
    {
        var deadline = timeout ?? TimeSpan.FromSeconds(15);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        while (sw.Elapsed < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }

        throw new TimeoutException(
            $"Condition was not met within {deadline.TotalSeconds}s: {description ?? condition.ToString()}");
    }
}
