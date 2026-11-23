using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArggonStores.Api.Filters;















public sealed class CacheSuccessfulResponsesOnlyAttribute : Attribute, IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {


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
