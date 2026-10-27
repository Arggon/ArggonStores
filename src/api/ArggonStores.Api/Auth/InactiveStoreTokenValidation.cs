using ArggonStores.Api.Extensions;
using ArggonStores.Application.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace ArggonStores.Api.Auth;

/// <summary>
/// JWT <c>OnTokenValidated</c> hook (#928): a staff token whose StoreId claim points
/// to a deactivated (or missing) store fails authentication, so every [Authorize]
/// endpoint answers 401 and the client re-authenticates, which login then refuses.
/// Tokens without a StoreId claim (customers, platform admin) are untouched, and
/// anonymous endpoints never require authentication, so the storefront is unaffected.
/// The answer is cached by <see cref="StoreActivityChecker"/> for its TTL.
/// </summary>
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
