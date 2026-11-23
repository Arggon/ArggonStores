





















using System.Diagnostics;

namespace ArggonStores.Web.Tests.Common;

public static class DebounceScheduleSync
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);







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
