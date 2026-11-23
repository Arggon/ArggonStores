using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;









public sealed class PlatformAdminWriteRateLimiter : IPlatformAdminWriteRateLimiter
{

    internal const int PruneMinIntervalMilliseconds = 1_000;


    internal const int MaxPartitions = 1_024;

    private readonly TimeProvider _clock;
    private readonly int _maxPartitions;
    private readonly long _gateStartTimestamp;
    private long _lastPruneMilliseconds;

    public PlatformAdminWriteRateLimiter(TimeProvider clock, int? maxPartitions = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _maxPartitions = maxPartitions is > 0 ? maxPartitions.Value : MaxPartitions;
        _gateStartTimestamp = clock.GetTimestamp();
    }


    internal ConcurrentDictionary<string, RateLimiter> Limiters { get; } = new(StringComparer.Ordinal);

    public ValueTask<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window));


        PruneIdleLimiters(window, GateMilliseconds());

        if (Limiters.TryGetValue(partitionKey, out var existing))
            return existing.AcquireAsync(1, cancellationToken);



        if (Limiters.Count >= _maxPartitions)
            return ValueTask.FromResult<RateLimitLease>(new CapRejectedLease(window));

        var created = new TimeProviderFixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            },
            _clock);

        if (!Limiters.TryAdd(partitionKey, created))
        {

            created.Dispose();
            if (Limiters.TryGetValue(partitionKey, out var winner))
                return winner.AcquireAsync(1, cancellationToken);

            return ValueTask.FromResult<RateLimitLease>(new CapRejectedLease(window));
        }

        return created.AcquireAsync(1, cancellationToken);
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;







    internal void PruneIdleLimiters(TimeSpan window, long nowMilliseconds)
    {
        while (true)
        {
            var last = Volatile.Read(ref _lastPruneMilliseconds);
            if (nowMilliseconds - last < PruneMinIntervalMilliseconds)
                return;
            if (Interlocked.CompareExchange(ref _lastPruneMilliseconds, nowMilliseconds, last) == last)
                break;
        }

        RemoveIdleBeyondThreshold(window * 2);
        EnforceCap(window);
    }







    internal void EnforceCap(TimeSpan window)
    {
        if (Limiters.Count <= _maxPartitions)
            return;


        var idleThreshold = window * 2;
        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }


        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            if (limiter.IdleDuration is not null)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }

    }

    private void RemoveIdleBeyondThreshold(TimeSpan idleThreshold)
    {
        foreach (var (key, limiter) in Limiters)
        {
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }
    }


    private sealed class CapRejectedLease(TimeSpan retryAfter) : RateLimitLease
    {
        private static readonly string[] Names = [MetadataName.RetryAfter.Name];

        public override bool IsAcquired => false;

        public override IEnumerable<string> MetadataNames => Names;

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (metadataName == MetadataName.RetryAfter.Name)
            {
                metadata = retryAfter;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
