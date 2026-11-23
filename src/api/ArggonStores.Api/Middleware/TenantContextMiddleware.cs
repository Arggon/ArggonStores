using ArggonStores.Api.Extensions;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Api.Middleware;












public sealed class TenantContextMiddleware
{
    public const string NormalizedSubdomainItemKey = "TenantNormalizedSubdomain";





    public const string StorefrontLookupSubdomainItemKey = "TenantStorefrontLookupSubdomain";

    private readonly RequestDelegate _next;

    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenant)
    {



        if (context.Request.Path.StartsWithSegments("/api/storefront")
            || (IsTestingTenantProbe(context) && context.Request.Query.ContainsKey("subdomain")))
        {
            await SetFromStorefrontSubdomainAsync(context, tenant);





            if (!tenant.HasStore
                && !context.Items.ContainsKey(StorefrontLookupSubdomainItemKey)
                && !IsOrderTokenDecidesStoreRoute(context)
                && context.User.Identity?.IsAuthenticated == true
                && context.User.GetStoreId() is Guid jwtStoreId)
            {
                context.Response.RegisterForDispose(tenant.RunAs(jwtStoreId, "jwt-store-id-claim"));
            }
        }
        else if (context.User.Identity?.IsAuthenticated == true
                 && context.User.GetStoreId() is Guid storeId)
        {
            context.Response.RegisterForDispose(tenant.RunAs(storeId, "jwt-store-id-claim"));
        }

        await _next(context);
    }





    private static bool IsTestingTenantProbe(HttpContext context) =>
        context.Request.Path.Equals("/__test/tenant-context", StringComparison.OrdinalIgnoreCase)
        && context.RequestServices.GetService<IHostEnvironment>()?.IsEnvironment("Testing") == true;





    private static bool IsOrderTokenDecidesStoreRoute(HttpContext context)
    {
        var path = context.Request.Path;
        if (path.Equals("/api/storefront/orders/status", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!path.StartsWithSegments("/api/storefront/orders", out var remainder))
        {
            return false;
        }

        var segments = (remainder.Value ?? string.Empty)
            .Trim('/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return segments.Length == 2
               && Guid.TryParse(segments[0], out _)
               && segments[1].Equals("payment-preference", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task SetFromStorefrontSubdomainAsync(
        HttpContext context,
        ITenantContext tenant)
    {
        var storeService = context.RequestServices.GetRequiredService<IStoreService>();

        var subdomain = context.Request.Query["subdomain"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(subdomain))
        {
            subdomain = context.Items["StoreSubdomain"] as string;
        }

        if (string.IsNullOrWhiteSpace(subdomain))
        {
            return;
        }

        var normalized = subdomain.Trim().ToLowerInvariant();



        context.Items[StorefrontLookupSubdomainItemKey] = normalized;

        var store = await storeService.GetBySubdomainAsync(normalized, context.RequestAborted);
        if (store is null || !store.IsActive)
        {
            return;
        }

        context.Response.RegisterForDispose(tenant.RunAs(store.Id, "storefront-subdomain"));
        context.Items[NormalizedSubdomainItemKey] = normalized;
    }
}
