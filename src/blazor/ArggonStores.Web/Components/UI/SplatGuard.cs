using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.UI;

/// <summary>
/// Shared filter for the attribute splat (<c>CaptureUnmatchedValues</c>) of the
/// UI primitives (<see cref="Button"/>, <see cref="Input"/>,
/// <see cref="LoadingSpinner"/>, <see cref="QuantityStepper"/>).
/// </summary>
/// <remarks>
/// <para>
/// Blazor does not sanitize splatted attribute names; in WebAssembly they reach
/// the real DOM via <c>setAttribute</c>, where any <c>on*</c> attribute with a
/// string value becomes a live inline event handler. Every component that
/// splatts <c>AdditionalAttributes</c> must funnel the dictionary through
/// <see cref="Filter"/> — the single choke point implementing the
/// <c>ui/attribute-splat-hardening</c> contract (issues #299 and #18):
/// </para>
/// <list type="bullet">
/// <item><c>class</c> is excluded (case-insensitive) — it is merged into the
/// component's computed classes via <see cref="FindClass"/>, never splatted
/// (issue #265).</item>
/// <item>Every <c>on*</c> attribute (case-insensitive) is removed and
/// reported: DEBUG builds throw naming the offender, release builds log a
/// warning (scrubbed against log forging) and keep rendering.</item>
/// </list>
/// </remarks>
public static class SplatGuard
{
    /// <summary>
    /// Returns a new dictionary with the splattable subset of
    /// <paramref name="additionalAttributes"/>: everything except <c>class</c>
    /// (case-insensitive) and <c>on*</c> attributes. The caller's instance is
    /// never aliased.
    /// </summary>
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

    /// <summary>
    /// Case-insensitively finds the splatted <c>class</c> value so components
    /// can merge it into their computed classes (issue #265). Returns
    /// <see langword="null"/> when absent.
    /// </summary>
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
        // Fail fast with the raw key: the message targets the developer at the
        // throw site, not a persisted log.
        throw new InvalidOperationException(
            $"{componentName}: the splatted attribute '{attributeKey}' starts with 'on' and is not allowed. " +
            "Inline event handlers must not reach the rendered element; use a declared event parameter instead.");
#else
        // Scrub line breaks so a hostile attribute name cannot forge log entries.
        logger.LogWarning(
            "{ComponentName}: the splatted attribute '{AttributeKey}' starts with 'on' and was removed from the rendered element; use a declared event parameter instead.",
            componentName,
            attributeKey.ReplaceLineEndings(" "));
#endif
    }
}
