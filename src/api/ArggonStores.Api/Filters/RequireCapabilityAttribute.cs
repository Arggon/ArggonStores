using ArggonStores.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Api.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireCapabilityAttribute : Attribute, IResourceFilter
{
    public RequireCapabilityAttribute(Capability capability)
    {
        Capability = capability;
    }

    public Capability Capability { get; }

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var policy = context.HttpContext.RequestServices.GetRequiredService<ICapabilityPolicy>();
        if (!policy.IsEnabled(Capability))
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
