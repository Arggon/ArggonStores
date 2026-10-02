using System.Diagnostics;

namespace ArggonStores.Web.Tests;

// Bounded condition-polling wait, the service-test analogue of bUnit's
// WaitForState/WaitForAssertion (which require a rendered component tree). Never
// asserts immediately after an awaited async operation: it loops on the condition
// with a hard timeout, so the assertion path is deterministic — no fixed sleeps.
//
// Issue #25: moved here from LocalStorageTestInfrastructure.cs (TestWait has no
// relationship with LocalStorage), switched from DateTime.UtcNow to Stopwatch
// (robust against wall-clock adjustments during a test run), and the
// TimeoutException now carries the timeout used AND an optional condition
// description, so a failing test points at WHICH condition timed out instead of
// the previous generic "Condition was not met within the timeout period.".
//
// bug-webtests-full-suite-flakes-under-load: the 1s default is a wall-clock bound
// the same flake family outran under load; aligned with the assembly-wide
// load-tolerant default (TestSuiteTiming / WaitUntil). Explicit call-site
// timeouts keep their meaning.
public static class TestWait
{
    public static async Task UntilAsync(
        Func<bool> condition,
        int timeoutMilliseconds = 10000,
        int pollMilliseconds = 10,
        string? description = null)
    {
        var timeout = TimeSpan.FromMilliseconds(timeoutMilliseconds);
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.Elapsed >= timeout)
                throw new TimeoutException(
                    $"TestWait condition was not met within {timeout.TotalMilliseconds}ms"
                    + (description is null ? "." : $": {description}"));
            await Task.Delay(pollMilliseconds);
        }
    }
}
