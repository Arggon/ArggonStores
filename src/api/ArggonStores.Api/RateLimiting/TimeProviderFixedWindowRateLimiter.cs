using System.Diagnostics.CodeAnalysis;
using System.Threading.RateLimiting;

namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Fixed-window limiter whose clock is injectable, mirroring the observable
/// behavior of <see cref="FixedWindowRateLimiter"/>. The framework limiters read
/// the wall clock internally (<c>Stopwatch</c> timestamps plus a
/// <c>System.Threading.Timer</c> replenisher) and expose no TimeProvider seam —
/// <c>RateLimiterOptions</c> and the built-in options types carry none on
/// net10.0 — so window-expiry behavior could not be driven deterministically from
/// tests. The login window test used to prove expiry by sleeping past the real
/// window, which raced the replenish timer under machine load
/// (task-pin-auth-ratelimit-test-determinism, spec-test-suite-determinism-129:
/// injectable time instead of wall-clock timers).
/// </summary>
/// <remarks>
/// <para>
/// <b>Production equivalence.</b> DI registers <see cref="TimeProvider.System"/>
/// by default (see <see cref="RateLimiterPolicyExtensions.AddAppRateLimiting"/>).
/// With it, timestamps are Stopwatch-based and the replenisher is a real timer
/// with the same due/period model the built-in uses (due = Window, period =
/// Window, anchored at limiter creation), so acquire decisions and Retry-After
/// metadata are unchanged. One deliberate refinement: the acquire path also rolls
/// the window once the configured window has fully elapsed, so permits return
/// exactly when the window expires instead of waiting for a lagging replenish
/// timer to be scheduled under load — the guarantee the Retry-After value already
/// makes. Decision bounds are identical: at most <see cref="FixedWindowRateLimiterOptions.PermitLimit"/>
/// leases per window, with the fixed-window 2x burst across a boundary that the
/// Order/Antiforgery/Webhook policies already document for non-interactive traffic.
/// </para>
/// <para>
/// <b>Scope.</b> Every registration in this app uses <c>QueueLimit = 0</c>, so the
/// built-in's queueing machinery is intentionally not replicated; the constructor
/// refuses <c>QueueLimit &gt; 0</c> so a future registration cannot silently
/// acquire different queueing semantics. The middleware's idle-partition eviction
/// (<c>DefaultPartitionedRateLimiter</c>, 10s idle limit) keeps working:
/// <see cref="IdleDuration"/> mirrors the built-in (null while a lease is held,
/// elapsed since the permits last returned to full otherwise), and the
/// <see cref="TimeProvider.CreateTimer"/> replenisher returns exhausted limiters
/// to their full budget so they become evictable exactly like the built-in's.
/// </para>
/// </remarks>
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
            // Same due/period model as the built-in limiter: replenish every
            // Window from limiter creation. With TimeProvider.System this is a
            // real timer; tests inject a FakeTimeProvider whose timers fire on
            // Advance, making the window expiry deterministic.
            _renewTimer = _timeProvider.CreateTimer(ReplenishFromTimer, this, _options.Window, _options.Window);
        }
    }

    /// <inheritdoc />
    public override TimeSpan ReplenishmentPeriod => _options.Window;

    /// <inheritdoc />
    public override bool IsAutoReplenishing => _options.AutoReplenishment;

    /// <inheritdoc />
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

    /// <inheritdoc />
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

    /// <inheritdoc />
    public override bool TryReplenish()
    {
        // Built-in parity: an auto-replenishing limiter replenishes through its
        // own timer, so the manual path is a no-op.
        if (_options.AutoReplenishment)
        {
            return false;
        }

        ReplenishInternal(_timeProvider.GetTimestamp());
        return true;
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken = default)
    {
        // QueueLimit is 0 (enforced in the constructor), so an asynchronous
        // acquisition can never queue and behaves exactly like the attempt path.
        return new ValueTask<RateLimitLease>(AttemptAcquireCore(permitCount));
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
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

    /// <summary>
    /// Rolls the window on acquire when it has fully elapsed, so permits return
    /// exactly when the window expires even if the replenish timer has not been
    /// scheduled yet (the lag that made the wall-clock test flaky). The caller
    /// holds <see cref="_lock"/>.
    /// </summary>
    private void RollWindowIfExpired()
    {
        var nowTicks = _timeProvider.GetTimestamp();
        if (_timeProvider.GetElapsedTime(_lastReplenishmentTick, nowTicks) < _options.Window)
        {
            return;
        }

        ReplenishCoreLocked(nowTicks);
    }

    /// <summary>
    /// Mirrors the built-in replenish: unconditionally replenishes when driven by
    /// the auto-replenish timer or the acquire-path rollover (both already know
    /// the window elapsed), and honors the elapsed guard only for the manual
    /// <see cref="TryReplenish"/> path.
    /// </summary>
    private void ReplenishInternal(long nowTicks)
    {
        lock (_lock)
        {
            ReplenishCoreLocked(nowTicks);
        }
    }

    /// <summary>The replenish body; the caller holds <see cref="_lock"/>.</summary>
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
            // All counters available, nothing to do.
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
        // Built-in formula: Retry-After spans the smallest number of whole windows
        // that can restore the requested permits.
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

    /// <summary>
    /// Lease shape of the built-in fixed-window limiter: failed leases carry the
    /// Retry-After metadata the OnRejected handler promotes into the response
    /// header, successful leases carry none.
    /// </summary>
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
