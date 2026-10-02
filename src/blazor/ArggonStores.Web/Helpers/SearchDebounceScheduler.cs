namespace ArggonStores.Web.Helpers;

/// <summary>
/// Shared search-debounce scheduler for the storefront catalog and the inventory
/// page (task-issue-56 / task-replace-remaining-systemtimerstimer-debounces,
/// replacing the System.Timers.Timer): each keystroke cancels the previous pending
/// delay and starts a new one, so the load fires only after the full 500 ms quiet
/// period. The delay runs through the TimeProvider resolved at schedule time
/// (Task.Delay(TimeSpan, TimeProvider, CancellationToken)) so tests drive it
/// deterministically with a FakeTimeProvider instead of waiting out a real timer.
/// Each pending delay is linked to the caller's disposal CTS at schedule time, so
/// disposal mid-debounce cancels it and no fetch (or post-dispose state write) can
/// happen afterwards.
/// </summary>
public sealed class SearchDebounceScheduler : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private readonly Func<CancellationTokenSource> _createLinkedCts;
    private readonly Func<Task> _load;
    private readonly TimeSpan _debounce;
    private CancellationTokenSource? _cts;
    private Task? _pendingLoad;

    private SearchDebounceScheduler(TimeSpan debounce, Func<CancellationTokenSource> createLinkedCts, Func<Task> load)
    {
        _debounce = debounce;
        _createLinkedCts = createLinkedCts;
        _load = load;
    }

    /// <summary>Creates a scheduler whose pending delays are linked to
    /// <paramref name="disposeCts"/>: cancelling it (component disposal) cancels any
    /// pending delay even if <see cref="Dispose"/> has not run yet.</summary>
    public static SearchDebounceScheduler LinkedTo(CancellationTokenSource disposeCts, Func<Task> load) =>
        LinkedTo(disposeCts, Debounce, load);

    /// <summary>Same as <see cref="LinkedTo(CancellationTokenSource, Func{Task})"/> with a
    /// caller-specific quiet period (bug-webtests-full-suite-flakes-under-load): the POS
    /// product search debounces at 300 ms while the catalog pages use 500 ms, and the
    /// quiet period is production behavior that must not change to share one scheduler.
    /// The delay still runs through the injected TimeProvider either way.</summary>
    public static SearchDebounceScheduler LinkedTo(CancellationTokenSource disposeCts, TimeSpan debounce, Func<Task> load) =>
        new(debounce, () => CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token), load);

    // Test seam (bug-debouncedsearch-bunit-test-is-flaky-under-load): awaiting this
    // task deterministically drives the asynchronous Task.Delay continuation and the
    // subsequent load to quiescence — no wall-clock polling, which raced the thread
    // pool under full-suite parallel load. Same convention as the other
    // InternalsVisibleTo test exposures in Services/.
    // Production never awaits this task (Schedule is fire-and-forget), so there is
    // no production await to bound with WaitAsync: the starvation-hang bound
    // (task-bound-debounce-seam-await-under-load) lives only at the test seam,
    // via the DebounceSeamAwait.AwaitSeam helper.
    internal Task? PendingLoad => _pendingLoad;

    /// <summary>Cancels any pending delay and starts a new one for this keystroke.
    /// The load itself runs on the caller's dispatcher (<c>InvokeAsync</c>), so its
    /// state writes render on the owning component.</summary>
    public void Schedule(TimeProvider? timeProvider)
    {
        CancelPendingLoad();
        var cts = _createLinkedCts();
        _cts = cts;
        _pendingLoad = RunAsync(cts, timeProvider ?? TimeProvider.System);
    }

    /// <summary>Cancels the pending delay without disposing the scheduler — used by
    /// fresh-visit reloads that must not fire the previous store's debounced search.
    /// The last task stays visible through <see cref="PendingLoad"/> (cancelled once
    /// awaited) so test seams keep their pre-refactor observable shape.</summary>
    public void CancelPendingLoad()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private async Task RunAsync(CancellationTokenSource cts, TimeProvider timeProvider)
    {
        try
        {
            await Task.Delay(_debounce, timeProvider, cts.Token);
            await _load();
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke or by disposal — expected, no fetch.
        }
    }

    public void Dispose()
    {
        CancelPendingLoad();
    }
}
