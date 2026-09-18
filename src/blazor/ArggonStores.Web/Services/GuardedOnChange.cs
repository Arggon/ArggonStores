using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;

/// <summary>
/// Shared guarded notification for state containers (spec state-container-error-
/// isolation-105): fires each <c>OnChange</c> subscriber in isolation so a throwing
/// subscriber can neither propagate the exception to the code that mutated the
/// state nor prevent co-subscribers later in the invocation list from being
/// notified. Subscriber faults are logged at Debug level with the same message
/// convention as <see cref="CartStateBase{TItem}"/>.
/// </summary>
internal static class GuardedOnChange
{
    /// <summary>
    /// Invokes every subscriber of <paramref name="onChange"/> inside its own
    /// try-catch. A subscriber that throws is logged via <paramref name="logger"/>
    /// at Debug level and skipped; the remaining subscribers still run and the
    /// exception never reaches the caller.
    /// </summary>
    internal static void Invoke(Action? onChange, ILogger logger, string source)
    {
        if (onChange is null)
            return;

        foreach (var handler in onChange.GetInvocationList().Cast<Action>())
        {
            try
            {
                handler();
            }
            catch (Exception ex)
            {
                // Error isolation: a failing subscriber must not crash the state container.
                logger.LogDebug(ex, "{Source} OnChange subscriber threw", source);
            }
        }
    }
}
