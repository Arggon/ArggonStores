namespace ArggonStores.Api.HealthChecks;

/// <summary>
/// #829 follow-up: bounds DB-backed health checks. A hung PostgreSQL (accepts TCP, never
/// answers) made /health/ready take ~24s. The token passed to the check is linked to a
/// short timeout, and <see cref="Task.WaitAsync(CancellationToken)"/> stops waiting even
/// if the driver ignores cancellation (e.g. while it opens the connection).
/// </summary>
internal static class HealthCheckTimeout
{
    public static readonly TimeSpan Database = TimeSpan.FromSeconds(3);

    /// <summary>Framework <c>timeout:</c> backstop on the registrations, derived so the two can't drift.</summary>
    public static readonly TimeSpan Backstop = Database + TimeSpan.FromSeconds(1);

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
