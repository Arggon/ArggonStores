using System.Diagnostics.CodeAnalysis;
using System.Threading.RateLimiting;

namespace ArggonStores.Api.RateLimiting;








































public sealed class TimeProviderFixedWindowRateLimiter : ReplenishingRateLimiter
{
    private static readonly RateLimitLease SuccessfulLease = new FixedWindowLease(true, null);
    private static readonly RateLimitLease FailedLease = new FixedWindowLease(false, null);

    private readonly TimeProvider _timeProvider;
    private readonly FixedWindowRateLimiterOptions _options;
    private readonly ITimer? _renewTimer;

    private readonly object _lock = new();
    private long _permitCount;
    private long _lastReplenishmentTick;
    private long? _idleSince;
    private long _successfulLeasesCount;
    private long _failedLeasesCount;
    private bool _disposed;

    public TimeProviderFixedWindowRateLimiter(FixedWindowRateLimiterOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (options.PermitLimit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.PermitLimit, "PermitLimit must be greater than zero.");
        }

        if (options.Window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Window, "Window must be greater than zero.");
        }

        if (options.QueueLimit != 0)
        {
            throw new NotSupportedException(
                "Queueing is not supported by this limiter; every registration in this app uses QueueLimit = 0.");
        }

        _timeProvider = timeProvider;
        _options = new FixedWindowRateLimiterOptions
        {
            PermitLimit = options.PermitLimit,
            QueueProcessingOrder = options.QueueProcessingOrder,
            QueueLimit = 0,
            Window = options.Window,
            AutoReplenishment = options.AutoReplenishment
        };

        _permitCount = options.PermitLimit;
        _idleSince = _lastReplenishmentTick = _timeProvider.GetTimestamp();

        if (_options.AutoReplenishment)
        {




            _renewTimer = _timeProvider.CreateTimer(ReplenishFromTimer, this, _options.Window, _options.Window);
        }
    }


    public override TimeSpan ReplenishmentPeriod => _options.Window;


    public override bool IsAutoReplenishing => _options.AutoReplenishment;


    public override TimeSpan? IdleDuration
    {
        get
        {
            lock (_lock)
            {
                ThrowIfDisposed();
                return _idleSince is { } idleSince ? _timeProvider.GetElapsedTime(idleSince) : null;
            }
        }
    }


    public override RateLimiterStatistics? GetStatistics()
    {
        lock (_lock)
        {
            ThrowIfDisposed();
            return new RateLimiterStatistics
            {
                CurrentAvailablePermits = _permitCount,
                CurrentQueuedCount = 0,
                TotalSuccessfulLeases = _successfulLeasesCount,
                TotalFailedLeases = _failedLeasesCount
            };
        }
    }


    public override bool TryReplenish()
    {


        if (_options.AutoReplenishment)
        {
            return false;
        }

        ReplenishInternal(_timeProvider.GetTimestamp());
        return true;
    }


    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        if (permitCount > _options.PermitLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(permitCount), permitCount, $"permitCount must be less or equal to {_options.PermitLimit}.");
        }

        lock (_lock)
        {
            if (TryLeaseUnsynchronized(permitCount, out var lease))
            {
                return lease;
            }

            _failedLeasesCount++;
            return CreateFailedWindowLease(permitCount);
        }
    }


    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken = default)
    {


        return new ValueTask<RateLimitLease>(AttemptAcquireCore(permitCount));
    }


    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _renewTimer?.Dispose();
        }
    }


    protected override ValueTask DisposeAsyncCore()
    {
        Dispose(true);
        return default;
    }

    private static void ReplenishFromTimer(object? state)
    {
        var limiter = (TimeProviderFixedWindowRateLimiter)state!;
        limiter.ReplenishInternal(limiter._timeProvider.GetTimestamp());
    }

    private bool TryLeaseUnsynchronized(int permitCount, [NotNullWhen(true)] out RateLimitLease? lease)
    {
        ThrowIfDisposed();
        RollWindowIfExpired();

        if (_permitCount >= permitCount)
        {
            _idleSince = null;
            _permitCount -= permitCount;
            _successfulLeasesCount++;
            lease = SuccessfulLease;
            return true;
        }

        lease = null;
        return false;
    }







    private void RollWindowIfExpired()
    {
        var nowTicks = _timeProvider.GetTimestamp();
        if (_timeProvider.GetElapsedTime(_lastReplenishmentTick, nowTicks) < _options.Window)
        {
            return;
        }

        ReplenishCoreLocked(nowTicks);
    }







    private void ReplenishInternal(long nowTicks)
    {
        lock (_lock)
        {
            ReplenishCoreLocked(nowTicks);
        }
    }


    private void ReplenishCoreLocked(long nowTicks)
    {
        if (_disposed)
        {
            return;
        }

        if (_timeProvider.GetElapsedTime(_lastReplenishmentTick, nowTicks) < _options.Window && !_options.AutoReplenishment)
        {
            return;
        }

        _lastReplenishmentTick = nowTicks;

        if (_permitCount >= _options.PermitLimit)
        {

            return;
        }

        _permitCount = _options.PermitLimit;

        if (_idleSince is null)
        {
            _idleSince = nowTicks;
        }
    }

    private FixedWindowLease CreateFailedWindowLease(int permitCount)
    {


        var replenishAmount = permitCount - (int)_permitCount;
        var replenishWindow = Math.Max(replenishAmount / _options.PermitLimit, 1);
        return new FixedWindowLease(false, TimeSpan.FromTicks(_options.Window.Ticks * replenishWindow));
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TimeProviderFixedWindowRateLimiter));
        }
    }






    private sealed class FixedWindowLease(bool isAcquired, TimeSpan? retryAfter) : RateLimitLease
    {
        private static readonly string[] AllMetadataNames = [MetadataName.RetryAfter.Name];

        public override bool IsAcquired { get; } = isAcquired;

        public override IEnumerable<string> MetadataNames => AllMetadataNames;

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (metadataName == MetadataName.RetryAfter.Name && retryAfter.HasValue)
            {
                metadata = retryAfter.Value;
                return true;
            }

            metadata = default;
            return false;
        }
    }
}
