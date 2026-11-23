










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
