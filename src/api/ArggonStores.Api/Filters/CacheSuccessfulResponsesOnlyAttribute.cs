using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArggonStores.Api.Filters;

/// <summary>
/// The PublicRead ResponseCache profile stamps Cache-Control in an action
/// filter — before any status code exists — so without this correction a 404
/// or 400 would advise browser/CDN caches to pin the error for the profile
/// duration. Applied to the output-cached public reads, it rewrites the header
/// to no-store whenever the action did not produce a 200, keeping the
/// cacheable directive on successful responses only (spec
/// public-endpoint-caching: only 200 responses carry cache headers; the
/// server-side OutputCache already refuses to store non-200s).
/// Runs in <see cref="IResultFilter.OnResultExecuting"/> because it is the
/// earliest point where the outcome is known (the response status code is not
/// written until the result executes) and the response has not started yet —
/// once the body streams, headers can no longer be modified.
/// </summary>
public sealed class CacheSuccessfulResponsesOnlyAttribute : Attribute, IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        // Ok(...) is an ObjectResult with a null status code, i.e. 200; the
        // NotFound/BadRequest results carry their codes explicitly.
        var statusCode = (context.Result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
        if (statusCode == StatusCodes.Status200OK)
        {
            return;
        }

        var response = context.HttpContext.Response;
        if (!response.HasStarted && response.Headers.ContainsKey("Cache-Control"))
        {
            response.Headers.CacheControl = "no-store";
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
