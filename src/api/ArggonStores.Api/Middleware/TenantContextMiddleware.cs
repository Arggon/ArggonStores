using ArggonStores.Api.Extensions;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Api.Middleware;

/// <summary>
/// Sets <see cref="ITenantContext"/> once per request (ADR-0008 / #1006 S1).
/// Storefront routes resolve the subdomain (query or host item) to a store and
/// call <see cref="ITenantContext.RunAs"/>. When no subdomain is present but the
/// caller is authenticated with a JWT <c>StoreId</c> (staff order/attention APIs
/// under <c>/api/storefront</c>), that claim is applied. Other authenticated routes
/// use the JWT claim alone. Missing claim / unknown subdomain leaves the context
/// unset (fail closed). Overrides are registered for dispose with the response.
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
            var storeService = context.RequestServices.GetRequiredService<IStoreService>();
            await SetFromStorefrontSubdomainAsync(context, tenant, storeService);
            // Staff JWT on /api/storefront/* without ?subdomain= (order list/status,
            // attention, etc.): subdomain lookup left tenant unset — apply StoreId claim.
            // Anonymous token-only paths stay unset and resolve via RunAsPlatform→RunAs.
            if (!tenant.HasStore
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

    private static async Task SetFromStorefrontSubdomainAsync(
        HttpContext context,
        ITenantContext tenant,
        IStoreService storeService)
    {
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
        // duplicate GetBySubdomain when the store was unknown/inactive.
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
