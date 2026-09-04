using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ArggonStores.Api.Auth;

/// <summary>
/// Antiforgery guard for /api/account mutations (design D5). Uses the framework's
/// IAntiforgery double-submit validation directly instead of
/// <c>[ValidateAntiForgeryToken]</c>, which pulls in MVC ViewFeatures services this
/// API does not otherwise register. Rejects with 400 when the cookie/header pair is
/// missing or invalid.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ValidateCustomerAntiforgeryAttribute : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(new
            {
                error = "Missing or invalid antiforgery token."
            });
        }
    }
}
