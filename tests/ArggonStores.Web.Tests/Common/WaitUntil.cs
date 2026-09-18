// Issue #260 — shared deadline-based wait helper.
// Replaces fixed Task.Delay synchronization in tests with deterministic
// polling on a condition, avoiding CI-only flakes under runner contention.
namespace ArggonStores.Web.Tests.Common;

public static class WaitUntil
{
    public static async Task WaitUntilAsync(
        Func<bool> condition,
        TimeSpan? timeout = null,
        string? description = null)
    {
        var deadline = timeout ?? TimeSpan.FromSeconds(5);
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
