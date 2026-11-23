namespace ArggonStores.Api.HealthChecks;







internal static class HealthCheckTimeout
{
    public static readonly TimeSpan Database = TimeSpan.FromSeconds(3);

    public static async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            return await operation(cts.Token).WaitAsync(cts.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Health check timed out after {timeout.TotalSeconds:0.#}s.", ex);
        }
    }
}
