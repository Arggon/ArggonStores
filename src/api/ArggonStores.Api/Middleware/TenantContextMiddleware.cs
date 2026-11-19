using ArggonStores.Api.Extensions;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Api.Middleware;

/// <summary>
/// Sets <see cref="ITenantContext"/> once per request (ADR-0008 / #1006 S1).
/// Storefront routes resolve the subdomain (query or host item) to a store and
/// call <see cref="ITenantContext.RunAs"/>. When <b>no subdomain was presented</b>
/// and the route is not token-decides-store, an authenticated JWT <c>StoreId</c>
/// (staff order/attention APIs under <c>/api/storefront</c>) is applied. An
/// unknown/inactive subdomain leaves the tenant unset so
/// <c>ResolveRequiredStoreAsync</c> returns 404 (#1019 / #1038 round 5). Other
/// authenticated routes use the JWT claim alone. Overrides are registered for
/// dispose with the response.
/// </summary>
public sealed class TenantContextMiddleware
{
    public const string NormalizedSubdomainItemKey = "TenantNormalizedSubdomain";

    /// <summary>
    /// Set to the normalized subdomain after middleware performs a storefront lookup,
    /// including unknown/inactive stores. Controllers use this to avoid a second DB hit.
    /// </summary>
    public const string StorefrontLookupSubdomainItemKey = "TenantStorefrontLookupSubdomain";

    private readonly RequestDelegate _next;

    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenant)
    {
        // Resolve IStoreService only on storefront (and the Testing probe). Bare
        // WebApplicationFactory hosts in Testing omit PosDbContext; injecting
        // IStoreService on every request would 500 anonymous config endpoints.
        if (context.Request.Path.StartsWithSegments("/api/storefront")
            || (IsTestingTenantProbe(context) && context.Request.Query.ContainsKey("subdomain")))
        {
            await SetFromStorefrontSubdomainAsync(context, tenant);
            // Staff JWT on /api/storefront/* only when no subdomain was presented at all
            // (query + host item empty → StorefrontLookupSubdomainItemKey unset). A
            // lookup miss (unknown/inactive) must leave tenant unset for #1019 404.
            // Token-only routes let the order token decide the store — never arm JWT
            // there (RunAs refuses B→A after platform resolve restores the JWT store).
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

    /// <summary>
    /// Testing-only: the <c>/__test/tenant-context</c> probe can pass
    /// <c>?subdomain=</c> to exercise storefront resolution on the same request.
    /// </summary>
    private static bool IsTestingTenantProbe(HttpContext context) =>
        context.Request.Path.Equals("/__test/tenant-context", StringComparison.OrdinalIgnoreCase)
        && context.RequestServices.GetService<IHostEnvironment>()?.IsEnvironment("Testing") == true;

    /// <summary>
    /// Routes where <c>X-Order-Token</c> selects the store (no subdomain). JWT must
    /// not arm ambient tenant — <see cref="ITenantContext.RunAs"/> cannot switch stores.
    /// </summary>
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
        // Always record the lookup key so ResolveRequiredStoreAsync can skip a
        // duplicate GetBySubdomain when the store was unknown/inactive — and so
        // JWT fallback knows a subdomain was presented (#1038 round 5).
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
