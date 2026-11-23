using ArggonStores.Api.Extensions;
using ArggonStores.Application.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace ArggonStores.Api.Auth;









public static class InactiveStoreTokenValidation
{
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        if (context.Principal?.GetStoreId() is not { } storeId)
            return;

        var checker = context.HttpContext.RequestServices.GetRequiredService<IStoreActivityChecker>();
        if (!await checker.IsActiveAsync(storeId, context.HttpContext.RequestAborted))
            context.Fail("Store is inactive.");
    }
}
