



using Xunit.Sdk;

namespace ArggonStores.Web.Tests.Common;











public static class DebounceSeamAwait
{











    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);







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
                "Thread-pool telemetry at the moment of the timeout: " +
                $"workerThreads={ThreadPool.ThreadCount} " +
                $"pendingWorkItems={ThreadPool.PendingWorkItemCount} " +
                $"completedWorkItems={ThreadPool.CompletedWorkItemCount}. " +
                "A large pending count means scheduler starvation (machine load), not a lost " +
                "continuation; rerun with concurrent-local.runsettings to isolate and capture " +
                "a blame hang dump.");
        }

        return seam;
    }
}
