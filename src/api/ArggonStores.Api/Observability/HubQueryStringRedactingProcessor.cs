using System.Diagnostics;
using OpenTelemetry;

namespace ArggonStores.Api.Observability;

internal sealed class HubQueryStringRedactingProcessor : BaseProcessor<Activity>
{
    public override void OnEnd(Activity activity)
    {
        var path = activity.GetTagItem("url.path") as string
            ?? activity.GetTagItem("http.target") as string;

        if (path is not null && path.StartsWith("/hubs", StringComparison.OrdinalIgnoreCase))
        {
            activity.SetTag("url.query", string.Empty);
            RedactQueryString(activity, "http.url");
            RedactQueryString(activity, "http.target");
        }

        base.OnEnd(activity);
    }

    private static void RedactQueryString(Activity activity, string tagName)
    {
        var value = activity.GetTagItem(tagName) as string;
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        var queryIndex = value.IndexOf('?');
        activity.SetTag(tagName, queryIndex < 0 ? value : value[..queryIndex]);
    }
}
