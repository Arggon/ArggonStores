using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.E2E.Tests;

// Dev POS port single source of truth (bug-pos-dev-port-8080-collision-silently-unhealthy):
// in local development the Blazor dev-server port comes from ONE knob, Parameters:pos-http-port
// (default 8080), and every dev-side origin the API needs is derived from it — the API's dev CORS
// origin, the MercadoPago storefront back_urls base and the OAuth post-login redirect. Before this
// contract, 8080 was restated in the AppHost + client config, so a foreign listener on 8080 left
// `pos` Unhealthy with the dashboard URL served by the other app and no way to move the port
// without editing CORS and the redirect.
//
// Publish/deploy is a different story and is covered by AppHostPublishCorsOriginsTests: there the
// origin is the live Static Web Apps host, supplied as pos-origin, and pos-http-port is ignored.
//
// These tests build the AppHost (no containers, no Azure) and read the resolved endpoint/env
// annotations, so they run without the E2E stack and carry no "E2E" trait. They live in a
// non-parallel collection because one theory mutates process-global environment variables.
[Collection(AppHostEnvironmentVariableCollection.Name)]
public sealed class AppHostDevPosPortTests
{
    // The parameters the E2E fixture hands the AppHost; pos-origin is deliberately absent —
    // local development must not depend on it at all.
    private static readonly string[] FixtureParameters =
    [
        "Parameters:jwt-secret=e2e-test-secret-0123456789-abcdefghijklmnop",
        "Parameters:seed-default-username=admin",
        "Parameters:seed-default-password=admin123",
        "Parameters:seed-default-role=Manager",
        "Parameters:db-automigrate=true",
        "Parameters:db-seeddata=true",
        "Parameters:mercadopago-client-id=e2e-test-client-id",
        "Parameters:mercadopago-client-secret=e2e-test-client-secret",
        "Parameters:mercadopago-redirect-uri=http://localhost:5000/api/stores/settings/mercadopago/oauth/callback",
        "Parameters:mercadopago-platform-access-token=e2e-test-platform-token",
        "Parameters:mercadopago-global-fallback=false",
        "Parameters:mercadopago-webhook-secret=e2e-test-webhook-secret",
    ];

    private static async Task<DistributedApplicationModel> BuildModelAsync(params string[] extra)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            [.. FixtureParameters, .. extra]);
        // BuildAsync allocates the model (endpoints included) without starting resources.
        var app = await appHost.BuildAsync();
        return app.Services.GetRequiredService<DistributedApplicationModel>();
    }

    private static int? PosHttpPort(DistributedApplicationModel model)
    {
        var pos = model.Resources.Single(r => r.Name == "pos");
        var endpoint = ((IResourceWithEndpoints)pos).Annotations
            .OfType<EndpointAnnotation>()
            .Single(e => e.Name == "http");
        return endpoint.Port;
    }

    // Resolves the environment a resource would start with, so the API-side env values can be
    // asserted without launching the API.
    private static async Task<Dictionary<string, string>> ResolveEnvironmentAsync(
        DistributedApplicationModel model,
        string resourceName)
    {
        var resource = model.Resources.Single(r => r.Name == resourceName);
        var environment = new Dictionary<string, object>();
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            var context = new EnvironmentCallbackContext(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                resource,
                environment,
                CancellationToken.None);
            await callback.Callback(context);
        }

        return environment.ToDictionary(pair => pair.Key, pair => pair.Value?.ToString() ?? string.Empty, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Default_DevPosBinds8080_AndEveryDerivedOriginAgrees()
    {
        var model = await BuildModelAsync();

        Assert.Equal(8080, PosHttpPort(model));

        var apiEnvironment = await ResolveEnvironmentAsync(model, "api");
        Assert.Equal("http://localhost:8080", apiEnvironment["Cors__AllowedOrigins__0"]);
        Assert.Equal("http://localhost:8080", apiEnvironment["PosSettings__StorefrontBaseUrl"]);
        Assert.Equal(
            "http://localhost:8080/inventory/store-settings",
            apiEnvironment["MercadoPagoApplication__OAuthSuccessRedirectUri"]);
        Assert.Equal(
            "http://localhost:8080/inventory/store-settings",
            apiEnvironment["MercadoPagoApplication__OAuthFailureRedirectUri"]);
    }

    [Theory]
    [InlineData(8090)]
    [InlineData(5180)]
    [InlineData(65535)]
    public async Task MovedPort_BindsIt_AndEveryDerivedOriginFollowsIt(int port)
    {
        var model = await BuildModelAsync($"Parameters:pos-http-port={port}");

        Assert.Equal(port, PosHttpPort(model));

        var expectedOrigin = $"http://localhost:{port}";
        var apiEnvironment = await ResolveEnvironmentAsync(model, "api");
        Assert.Equal(expectedOrigin, apiEnvironment["Cors__AllowedOrigins__0"]);
        Assert.Equal(expectedOrigin, apiEnvironment["PosSettings__StorefrontBaseUrl"]);
        Assert.Equal(
            $"{expectedOrigin}/inventory/store-settings",
            apiEnvironment["MercadoPagoApplication__OAuthSuccessRedirectUri"]);
        Assert.Equal(
            $"{expectedOrigin}/inventory/store-settings",
            apiEnvironment["MercadoPagoApplication__OAuthFailureRedirectUri"]);
        // No stale 8080 anywhere the SPA origin is published to the API.
        Assert.DoesNotContain(
            apiEnvironment.Values,
            value => value.Contains(":8080", StringComparison.Ordinal));
    }

    // The underscore spelling an operator gets from env vars / deploy scripts must move the port
    // too: Aspire does not normalize a dashed KEY from the underscore env form, so the AppHost
    // reads both (verified against the testing builder, not assumed).
    [Theory]
    [InlineData("Parameters__pos-http-port", 8092)]
    [InlineData("Parameters__pos_http_port", 8093)]
    public async Task EnvironmentVariableSpelling_MovesThePort(string envName, int port)
    {
        var previousDashed = Environment.GetEnvironmentVariable("Parameters__pos-http-port");
        var previousUnderscored = Environment.GetEnvironmentVariable("Parameters__pos_http_port");
        Environment.SetEnvironmentVariable("Parameters__pos-http-port", null);
        Environment.SetEnvironmentVariable("Parameters__pos_http_port", null);
        Environment.SetEnvironmentVariable(envName, port.ToString());
        try
        {
            var model = await BuildModelAsync();

            Assert.Equal(port, PosHttpPort(model));
            var apiEnvironment = await ResolveEnvironmentAsync(model, "api");
            Assert.Equal($"http://localhost:{port}", apiEnvironment["Cors__AllowedOrigins__0"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Parameters__pos-http-port", previousDashed);
            Environment.SetEnvironmentVariable("Parameters__pos_http_port", previousUnderscored);
        }
    }

    // Local development must not require pos-origin: that parameter is the deploy-time SWA origin.
    [Fact]
    public async Task Dev_DoesNotDeclarePosOriginParameter()
    {
        var model = await BuildModelAsync();

        Assert.DoesNotContain(model.Resources.OfType<ParameterResource>(), p => p.Name == "pos-origin");
        Assert.Contains(model.Resources.OfType<ParameterResource>(), p => p.Name == "mercadopago-redirect-uri");
    }

    [Theory]
    [InlineData("not-a-port")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("80.5")]
    public async Task InvalidPort_FailsTheAppHostNamingTheParameter(string bad)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => BuildModelAsync($"Parameters:pos-http-port={bad}"));

        var inner = ex is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.First()
            : ex;
        while (inner is not InvalidOperationException && inner.InnerException is not null)
        {
            inner = inner.InnerException;
        }

        Assert.IsType<InvalidOperationException>(inner);
        Assert.Contains("pos-http-port", inner.Message);
    }

    // The knob is a local-dev seam: publish must not even read it, so a stale or typo'd value
    // in a developer's environment can never fail or alter a production publish.
    [Theory]
    [InlineData("not-a-port")]
    [InlineData("0")]
    [InlineData("65536")]
    public async Task Publish_IgnoresTheDevPortKnob_EvenWhenInvalid(string bad)
    {
        var outputPath = Path.Combine(Path.GetTempPath(), "arggon-devport-publish-" + Guid.NewGuid().ToString("N"));
        try
        {
            var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            [
                "--operation", "publish",
                "--step", "publish",
                "--output-path", outputPath,
                "--clear-cache", "true",
                .. AppHostPublishAutoMigrateTests.ProdDeployParameters,
                $"Parameters:pos-http-port={bad}",
            ]);
            await using var app = await appHost.BuildAsync();
            await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));

            var apiBicep = await File.ReadAllTextAsync(Path.Combine(outputPath, "api", "api.bicep"));
            // No dev port and no dev-derived origin leaked into the published manifest.
            Assert.DoesNotContain("pos-http-port", apiBicep, StringComparison.Ordinal);
            // pos-origin still drives every origin the SPA needs.
            Assert.Contains("pos_origin_value", apiBicep, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(outputPath))
            {
                Directory.Delete(outputPath, recursive: true);
            }
        }
    }
}
