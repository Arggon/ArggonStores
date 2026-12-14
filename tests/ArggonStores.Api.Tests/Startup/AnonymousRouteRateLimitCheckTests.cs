using ArggonStores.Api.Startup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace ArggonStores.Tests.Startup;

public class AnonymousRouteRateLimitCheckTests
{
    private static readonly ControllerActionDescriptor Controller = new();
    private static readonly AllowAnonymousAttribute Anonymous = new();
    private static readonly AuthorizeAttribute Authenticated = new();
    private static readonly EnableRateLimitingAttribute Limited = new("PublicReadPolicy");

    [Fact]
    public void AnonymousApiRoute_WithoutLimiter_ThrowsAndNamesEveryRoute()
    {
        Endpoint[] endpoints =
        [
            Route("GET", "api/config/features", Controller, Anonymous),
            Route("GET", "api/public/stores", Controller, Anonymous, Limited),
            Route("POST", "api/config/flags", Controller, Anonymous)
        ];

        var error = Assert.Throws<InvalidOperationException>(
            () => AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints));

        Assert.Contains("GET api/config/features", error.Message);
        Assert.Contains("POST api/config/flags", error.Message);
        Assert.DoesNotContain("api/public/stores", error.Message);
    }

    [Fact]
    public void AnonymousApiRoute_WithLimiter_Passes()
    {
        Endpoint[] endpoints = [Route("GET", "api/config/features", Controller, Anonymous, Limited)];

        AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints);
    }

    [Fact]
    public void AuthenticatedApiRoute_WithoutLimiter_Passes()
    {
        Endpoint[] endpoints = [Route("GET", "api/stores/settings", Controller, Authenticated)];

        AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints);
    }

    [Fact]
    public void ExemptAnonymousApiRoute_WithoutLimiter_Passes()
    {
        Endpoint[] endpoints = [Route("GET", "api/product-images/{imageId:guid}", Controller, Anonymous)];

        AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(
            endpoints, ["GET api/product-images/{imageId:guid}"]);
    }

    [Fact]
    public void AnonymousApiRoute_ThatAlsoCarriesAuthorize_StillNeedsLimiter()
    {
        Endpoint[] endpoints = [Route("GET", "api/marketplace/search", Controller, Authenticated, Anonymous)];

        var error = Assert.Throws<InvalidOperationException>(
            () => AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints));

        Assert.Contains("GET api/marketplace/search", error.Message);
    }

    [Fact]
    public void AnonymousControllerRoute_OutsideApi_Passes()
    {
        Endpoint[] endpoints = [Route("GET", "health/live", Controller, Anonymous)];

        AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints);
    }

    [Fact]
    public void AnonymousNonControllerRoute_UnderApi_Passes()
    {
        Endpoint[] endpoints = [Route("GET", "api/status", Anonymous)];

        AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints);
    }

    [Fact]
    public void UnannotatedControllerRoute_UnderApi_WithoutLimiter_Throws()
    {
        Endpoint[] endpoints = [Route("GET", "api/public/open", Controller)];

        var error = Assert.Throws<InvalidOperationException>(
            () => AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints));

        Assert.Contains("GET api/public/open", error.Message);
    }

    [Fact]
    public void AnonymousApiRoute_WithLeadingSlash_WithoutLimiter_Throws()
    {
        Endpoint[] endpoints = [Route("GET", "/api/public/leading", Controller, Anonymous)];

        var error = Assert.Throws<InvalidOperationException>(
            () => AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints));

        Assert.Contains("GET /api/public/leading", error.Message);
    }

    [Fact]
    public void AnonymousApiRoute_WithoutHttpMethodMetadata_ThrowsInvalidOperationException()
    {
        Endpoint[] endpoints =
        [
            new RouteEndpoint(
                _ => Task.CompletedTask,
                RoutePatternFactory.Parse("api/public/any"),
                order: 0,
                new EndpointMetadataCollection(Controller, Anonymous),
                displayName: null)
        ];

        var error = Assert.Throws<InvalidOperationException>(
            () => AnonymousRouteRateLimitCheck.EnsureAnonymousRoutesAreLimited(endpoints));

        Assert.Contains("ANY api/public/any", error.Message);
    }

    private static Endpoint Route(string method, string pattern, params object[] metadata) =>
        new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(pattern),
            order: 0,
            new EndpointMetadataCollection(metadata.Prepend(new HttpMethodMetadata([method]))),
            displayName: null);
}
