using ArggonStores.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace ArggonStores.Tests.Middleware;

/// <summary>
/// Host → store subdomain parsing. The API's own custom domain (api.arggonstores.com, domain
/// step 2) must never be treated as a store, so storefront and webhook requests on it behave
/// exactly as on the Container App FQDN.
/// </summary>
public class SubdomainMiddlewareTests
{
    [Theory]
    [InlineData("tienda.arggonstores.com", "tienda")]
    [InlineData("api.arggonstores.com", null)]
    [InlineData("API.arggonstores.com", null)]
    [InlineData("www.arggonstores.com", null)]
    [InlineData("arggonstores.com", null)]
    [InlineData("api.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io", null)]
    [InlineData("localhost:5000", null)]
    public async Task Host_SetsStoreSubdomainOnlyForStoreHosts(string host, string? expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        var calledNext = false;
        var middleware = new SubdomainMiddleware(_ =>
        {
            calledNext = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(calledNext);
        Assert.Equal(expected, context.Items.TryGetValue("StoreSubdomain", out var value) ? value as string : null);
    }
}
