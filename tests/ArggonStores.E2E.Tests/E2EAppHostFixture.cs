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

    // task-e2e-split-startup-and-assert-timeouts: two budgets instead of one.
    // StartupTimeout covers environment-bound waits — AppHost build/start, the
    // pos resource turning healthy, and the WASM runtime boot in the browser —
    // and stays long in CI (cold containers, cold runtime download).
    public static TimeSpan StartupTimeout =>
        Environment.GetEnvironmentVariable("CI") is not null
            ? TimeSpan.FromMinutes(5)
            : TimeSpan.FromSeconds(30);

    // AssertionTimeout bounds every Playwright Expect / WaitFor and every polling
    // deadline once the app is up, so a real assertion failure in CI fails in
    // ~30 s instead of burning the 5 min startup budget. Override with
    // E2E_ASSERTION_TIMEOUT_SECONDS (positive integer) for slow local boxes.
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

        // The AppHost gives Postgres a named data volume (WithDataVolume) so local
        // dev keeps its data. Under the test builder that name is stable across
        // runs on the same agent, so seeded stock (e.g. "Leche Entera 1L") was
        // consumed run after run until storefront search and checkout tests
        // failed. Strip volume mounts so every E2E run starts from a fresh seed.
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
