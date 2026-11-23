using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace ArggonStores.E2E.Tests;

public sealed class E2EAppHostFixture : IAsyncLifetime
{
    private DistributedApplication? _app;
    private HttpClient? _apiClient;
    private string? _posBaseUrl;

    public DistributedApplication App =>
        _app ?? throw new InvalidOperationException("The AppHost has not been started.");

    public string PosBaseUrl => _posBaseUrl ??= App.GetEndpoint("pos").ToString();

    public HttpClient ApiClient => _apiClient ??= App.CreateHttpClient("api");





    public static TimeSpan StartupTimeout =>
        Environment.GetEnvironmentVariable("CI") is not null
            ? TimeSpan.FromMinutes(5)
            : TimeSpan.FromSeconds(30);





    public static TimeSpan AssertionTimeout =>
        int.TryParse(Environment.GetEnvironmentVariable("E2E_ASSERTION_TIMEOUT_SECONDS"), out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromSeconds(30);

    public async Task InitializeAsync()
    {
        var appHost = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AppHost>(
            [
                "Parameters:jwt-secret=e2e-test-secret-0123456789-abcdefghijklmnop",
                "Parameters:seed-default-username=admin",
                "Parameters:seed-default-password=admin123",
                "Parameters:seed-default-role=Manager",
                "Parameters:db-automigrate=true",
                "Parameters:db-seeddata=true",
                "Parameters:mercadopago-client-id=e2e-test-client-id",
                "Parameters:mercadopago-client-secret=e2e-test-client-secret",
                // The MP OAuth callback is the API route (not the POS host): a dummy value is
                // enough because the suite never runs a real MercadoPago authorization.
                "Parameters:mercadopago-redirect-uri=http://localhost:5000/api/stores/settings/mercadopago/oauth/callback",
                "Parameters:mercadopago-platform-access-token=e2e-test-platform-token",
                "Parameters:mercadopago-global-fallback=false",
                "Parameters:mercadopago-webhook-secret=e2e-test-webhook-secret",
                // No pos-origin here: under the testing builder the AppHost runs as local
                // development, where the POS origin derives from Parameters:pos-http-port
                // (default 8080) instead of the deploy-time SWA origin
                // (bug-pos-dev-port-8080-collision-silently-unhealthy).
            ])
            .WaitAsync(StartupTimeout);






        foreach (var resource in appHost.Resources)
        {
            var volumes = resource.Annotations
                .OfType<ContainerMountAnnotation>()
                .Where(m => m.Type == ContainerMountType.Volume)
                .ToList();
            foreach (var volume in volumes)
            {
                resource.Annotations.Remove(volume);
            }
        }

        var app = await appHost.BuildAsync().WaitAsync(StartupTimeout);
        await app.StartAsync().WaitAsync(StartupTimeout);

        await app.ResourceNotifications
            .WaitForResourceHealthyAsync("pos", CancellationToken.None)
            .WaitAsync(StartupTimeout);

        _app = app;
    }

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
            _app = null;
        }

        _apiClient?.Dispose();
        _apiClient = null;
    }
}
