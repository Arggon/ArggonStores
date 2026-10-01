using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Adapts a <see cref="FakeTimeProvider"/> to the <see cref="ISystemClock"/> that
/// <see cref="MemoryCacheOptions.Clock"/> accepts, so tests drive cache TTL
/// expiry deterministically with <see cref="FakeTimeProvider.Advance"/> instead
/// of wall-clock sleeps (task-remaining-timing-apitests).
/// </summary>
public sealed class FakeTimeClock(FakeTimeProvider timeProvider) : ISystemClock
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();
}
