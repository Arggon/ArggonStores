using Aspire.Hosting.Azure.AppContainers;
using Azure.Provisioning.AppContainers;

var builder = DistributedApplication.CreateBuilder(args);

// ═══════════════════════════════════════════
// Parameters (secrets and seed config, supplied at deploy time)
// Env-var keys (Jwt__Secret, SEED_*, PosSettings__MercadoPago__*) are mapped
// onto these parameters via WithEnvironment(...)
// ═══════════════════════════════════════════
var jwtSecret = builder.AddParameter("jwt-secret", secret: true);
var mercadopagoAccessToken = builder.AddParameter("mercadopago-access-token", secret: true);
var mercadopagoPublicKey = builder.AddParameter("mercadopago-public-key", secret: true);
var mercadopagoWebhookSecret = builder.AddParameter("mercadopago-webhook-secret", secret: true);
var mercadopagoEnabled = builder.AddParameter("mercadopago-enabled");
var seedDefaultPassword = builder.AddParameter("seed-default-password", secret: true);
var seedDefaultUsername = builder.AddParameter("seed-default-username");
var seedDefaultRole = builder.AddParameter("seed-default-role");
// appsettings.json ships AutoMigrate/SeedData=false; ACA runs as Production,
// so they must be supplied at deploy time for the schema to exist
var dbAutoMigrate = builder.AddParameter("db-automigrate");
var dbSeedData = builder.AddParameter("db-seeddata");
// The Blazor WASM POS is hosted on Azure Static Web Apps (see design doc);
// its origin is only known after the SWA deployment, so it is a parameter.
// Dev value lives in AppHost user-secrets (Parameters:pos-origin); production
// is supplied at deploy time via Parameters__pos_origin=...
var posOrigin = builder.AddParameter("pos-origin");

// ═══════════════════════════════════════════
// Database
// ═══════════════════════════════════════════
var postgres = builder.AddAzurePostgresFlexibleServer("postgres")
    .RunAsContainer(container => container
        .WithDataVolume()
        .WithPgAdmin());
var storesDb = postgres.AddDatabase("stores-db", "stores");

// ═══════════════════════════════════════════
// .NET API
// ═══════════════════════════════════════════
var api = builder.AddProject<Projects.ArggonStores_Api>("api")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithHttpHealthCheck("/health/ready")
    .PublishAsAzureContainerApp((_, containerApp) =>
    {
        // Cost optimization: scale-to-zero on the Consumption plan stops
        // vCPU/memory billing when there is no HTTP traffic (the platform
        // applies a default HTTP scale rule; cold-start latency is a trade-off).
        containerApp.Template.Scale = new ContainerAppScale
        {
            MinReplicas = 0,
            MaxReplicas = 10,
        };
    })
    // Aspire injects as ConnectionStrings__stores-db, but API expects DefaultConnection
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)
    // Jwt__Secret maps to Jwt:Secret in ASP.NET Core config; the env-var name
    // doubles as the ACA secret name, and ':' is invalid in secret names
    .WithEnvironment("Jwt__Secret", jwtSecret)
    .WithEnvironment("SEED_DEFAULT_USERNAME", seedDefaultUsername)
    .WithEnvironment("SEED_DEFAULT_PASSWORD", seedDefaultPassword)
    .WithEnvironment("SEED_DEFAULT_ROLE", seedDefaultRole)
    .WithEnvironment("Database__AutoMigrate", dbAutoMigrate)
    .WithEnvironment("Database__SeedData", dbSeedData)
    .WithEnvironment("PosSettings__MercadoPago__AccessToken", mercadopagoAccessToken)
    .WithEnvironment("PosSettings__MercadoPago__PublicKey", mercadopagoPublicKey)
    .WithEnvironment("PosSettings__MercadoPago__WebhookSecret", mercadopagoWebhookSecret)
    .WithEnvironment("PosSettings__MercadoPago__Enabled", mercadopagoEnabled)
    .WithExternalHttpEndpoints();

// ═══════════════════════════════════════════
// Blazor WASM POS
// Local development only: the WASM DevServer serves the SPA on a local dev port.
// The production frontend is published to Azure Static Web Apps (SWA) — the
// WASM standalone output has no server executable, so it cannot run as an ACA
// container (see design doc). Excluded from the manifest so `aspire deploy`
// only publishes API + Postgres; the SPA origin reaches the API via CORS.
// ═══════════════════════════════════════════
var pos = builder.AddProject<Projects.ArggonStores_Web>("pos")
    .WithHttpEndpoint(name: "http", port: 8080)
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/")
    .WithExternalHttpEndpoints()
    .ExcludeFromManifest();

// API base URL comes from the AppHost-managed endpoint
api.WithEnvironment("ARGGONSTORES_API_BASE_URL", api.GetEndpoint("http"));

// ═══════════════════════════════════════════
// DbScripts — one-time database operations (ACA manual job)
// Runs on demand: az containerapp job start --name db-scripts ...
// One command per one-time operation (see scripts/ArggonStores.DbScripts).
// ═══════════════════════════════════════════
var dbScripts = builder.AddProject<Projects.ArggonStores_DbScripts>("db-scripts")
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)
    .PublishAsAzureContainerAppJob((_, job) =>
    {
        job.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
    });
// CORS: the storefront origin is required in non-development environments;
// in production it is the SWA origin (Parameters__pos_origin=...)
api.WithEnvironment("Cors__AllowedOrigins__0", posOrigin);
// ACA maps the api endpoint to container port 8080 (HTTP_PORTS), but Program.cs
// hardcodes ListenAnyIP(5000) whenever ASPNETCORE_URLS is unset — which ACA is.
// Pin ASPNETCORE_URLS outside dev so the app binds the ACA target port.
if (builder.Environment.EnvironmentName != "Development")
{
    api.WithEnvironment("ASPNETCORE_URLS", "http://+:8080");
}

builder.AddAzureContainerAppEnvironment("aca-env");

builder.Build().Run();
