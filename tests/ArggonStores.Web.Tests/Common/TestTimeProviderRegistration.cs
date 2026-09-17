using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Narrow shared registration for <see cref="TimeProvider"/> in bUnit tests
/// (issue #25, coordinator addition). After PR #140, components resolve the clock
/// from DI, and 15+ test classes repeat
/// <c>Services.AddSingleton(TimeProvider.System)</c> (or register a
/// <see cref="FakeTimeProvider"/>). This keeps one place that knows HOW the clock
/// is registered; the DI base-class deduplication itself is tracked separately
/// (task-issue-19) — do not grow this into that.
/// </summary>
public static class TestTimeProviderRegistration
{
    /// <summary>Registers <paramref name="timeProvider"/> (default
    /// <see cref="TimeProvider.System"/>) as the DI singleton components resolve.</summary>
    public static IServiceCollection AddTimeProvider(this IServiceCollection services, TimeProvider? timeProvider = null)
    {
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        return services;
    }

    /// <summary>Registers <paramref name="fakeTimeProvider"/> as the DI
    /// <see cref="TimeProvider"/>; advance its clock to drive debounces/timers
    /// deterministically.</summary>
    public static IServiceCollection AddTimeProvider(this IServiceCollection services, FakeTimeProvider fakeTimeProvider)
    {
        services.AddSingleton<TimeProvider>(fakeTimeProvider);
        return services;
    }
}
