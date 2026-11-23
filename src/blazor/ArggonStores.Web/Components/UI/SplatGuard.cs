using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.UI;
























public static class SplatGuard
{






    public static Dictionary<string, object> Filter(
        Dictionary<string, object>? additionalAttributes,
        string componentName,
        ILogger logger)
    {
        var attributes = new Dictionary<string, object>();

        if (additionalAttributes is not { Count: > 0 })
        {
            return attributes;
        }

        foreach (var (key, value) in additionalAttributes)
        {
            if (string.Equals(key, "class", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (key.StartsWith("on", StringComparison.OrdinalIgnoreCase))
            {
                ReportBlockedAttribute(logger, componentName, key);
                continue;
            }

            attributes.Add(key, value);
        }

        return attributes;
    }






    public static string? FindClass(Dictionary<string, object>? additionalAttributes)
    {
        if (additionalAttributes is not { Count: > 0 })
        {
            return null;
        }

        foreach (var (key, value) in additionalAttributes)
        {
            if (string.Equals(key, "class", StringComparison.OrdinalIgnoreCase))
            {
                return value?.ToString();
            }
        }

        return null;
    }

    private static void ReportBlockedAttribute(ILogger logger, string componentName, string attributeKey)
    {
#if DEBUG


        throw new InvalidOperationException(
            $"{componentName}: the splatted attribute '{attributeKey}' starts with 'on' and is not allowed. " +
            "Inline event handlers must not reach the rendered element; use a declared event parameter instead.");
#else
        
        logger.LogWarning(
            "{ComponentName}: the splatted attribute '{AttributeKey}' starts with 'on' and was removed from the rendered element; use a declared event parameter instead.",
            componentName,
            attributeKey.ReplaceLineEndings(" "));
#endif
    }
}
