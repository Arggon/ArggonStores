using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Startup;

public static class AnonymousRouteRateLimitCheck
{
    private const string ApiRoutePrefix = "api/";

    private static readonly (string Route, string Reason)[] Exemptions = [];

    public static void EnsureAnonymousRoutesAreLimited(IEndpointRouteBuilder endpoints) =>
        EnsureAnonymousRoutesAreLimited(endpoints.DataSources.SelectMany(source => source.Endpoints));

    public static void EnsureAnonymousRoutesAreLimited(
        IEnumerable<Endpoint> endpoints,
        IEnumerable<string>? exemptRoutes = null)
    {
        var exempt = exemptRoutes ?? Exemptions.Select(exemption => exemption.Route);

        var unlimited = endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => IsAnonymousControllerRoute(endpoint)
                && endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>() is null)
            .Select(Describe)
            .Where(route => !exempt.Contains(route, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (unlimited.Count > 0)
        {
            throw new InvalidOperationException(
                $"Anonymous controller routes under /api have no rate limiter: {string.Join(", ", unlimited)}. "
                + $"Add [EnableRateLimiting] to the action or its controller, "
                + $"or list the route with a reason in {nameof(AnonymousRouteRateLimitCheck)}.{nameof(Exemptions)}.");
        }
    }

    private static bool IsAnonymousControllerRoute(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText is { } route
        && route.TrimStart('/').StartsWith(ApiRoutePrefix, StringComparison.OrdinalIgnoreCase)
        && endpoint.Metadata.GetMetadata<ActionDescriptor>() is not null
        && (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
            || endpoint.Metadata.GetMetadata<IAuthorizeData>() is null);

    private static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods;
        var verb = methods is { Count: > 0 } ? string.Join(", ", methods) : "ANY";
        return $"{verb} {endpoint.RoutePattern.RawText}";
    }
}
