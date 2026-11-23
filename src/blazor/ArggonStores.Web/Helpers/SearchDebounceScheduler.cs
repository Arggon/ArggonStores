namespace ArggonStores.Web.Helpers;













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




    public static SearchDebounceScheduler LinkedTo(CancellationTokenSource disposeCts, Func<Task> load) =>
        LinkedTo(disposeCts, Debounce, load);






    public static SearchDebounceScheduler LinkedTo(CancellationTokenSource disposeCts, TimeSpan debounce, Func<Task> load) =>
        new(debounce, () => CancellationTokenSource.CreateLinkedTokenSource(disposeCts.Token), load);










    internal Task? PendingLoad => _pendingLoad;




    public void Schedule(TimeProvider? timeProvider)
    {
        CancelPendingLoad();
        var cts = _createLinkedCts();
        _cts = cts;
        _pendingLoad = RunAsync(cts, timeProvider ?? TimeProvider.System);
    }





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

        }
    }

    public void Dispose()
    {
        CancelPendingLoad();
    }
}
