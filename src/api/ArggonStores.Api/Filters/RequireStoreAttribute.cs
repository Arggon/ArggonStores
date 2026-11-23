using ArggonStores.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ArggonStores.Api.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public class RequireStoreAttribute : ActionFilterAttribute
{
    public string ParameterName { get; set; } = "storeId";






    public bool UniformNotFound { get; set; }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            await next();
            return;
        }

        var storeId = context.HttpContext.User.GetStoreId();
        if (storeId is null)
        {
            context.Result = new ForbidResult();
            return;
        }

        if (context.ActionArguments.TryGetValue(ParameterName, out var value)
            && value is Guid parameterId
            && parameterId != storeId.Value)
        {
            context.Result = UniformNotFound
                ? new NotFoundResult()
                : new ForbidResult();
            return;
        }

        await next();
    }
}
