using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Services;









internal static class GuardedOnChange
{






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

                logger.LogDebug(ex, "{Source} OnChange subscriber threw", source);
            }
        }
    }
}
