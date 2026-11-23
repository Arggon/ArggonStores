using System.Diagnostics;

namespace ArggonStores.Web.Tests;

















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
