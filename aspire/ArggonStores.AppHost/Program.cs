var builder = DistributedApplication.CreateBuilder(args);

// ═══════════════════════════════════════════
// Database
// ═══════════════════════════════════════════
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithPgAdmin();
var storesDb = postgres.AddDatabase("stores-db", "stores");

// ═══════════════════════════════════════════
// .NET API
// ═══════════════════════════════════════════
var api = builder.AddProject<Projects.ArggonStores_Api>("api")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithHttpHealthCheck("/health/ready")
    // Aspire injects as ConnectionStrings__stores-db, but API expects DefaultConnection
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)
    .WithEnvironment("Jwt:Secret", Environment.GetEnvironmentVariable("JWT_SECRET") ?? "dev-secret-12345")
    .WithEnvironment("SEED_DEFAULT_USERNAME", builder.Configuration["SEED_DEFAULT_USERNAME"] ?? "admin")
    .WithEnvironment("SEED_DEFAULT_PASSWORD", builder.Configuration["SEED_DEFAULT_PASSWORD"] ?? "admin123")
    .WithEnvironment("SEED_DEFAULT_ROLE", builder.Configuration["SEED_DEFAULT_ROLE"] ?? "manager")
    .WithEnvironment("ARGGONSTORES_STOREFRONT_BASE_URL", builder.Configuration["ARGGONSTORES_STOREFRONT_BASE_URL"] ?? "http://localhost:8080")
    .WithEnvironment("ARGGONSTORES_API_BASE_URL", builder.Configuration["ARGGONSTORES_API_BASE_URL"] ?? "http://localhost:5000")
    .WithEnvironment("PosSettings__MercadoPago__AccessToken",
        builder.Configuration["MERCADOPAGO_ACCESS_TOKEN"] ?? "")
    .WithEnvironment("PosSettings__MercadoPago__PublicKey",
        builder.Configuration["MERCADOPAGO_PUBLIC_KEY"] ?? "")
    .WithEnvironment("PosSettings__MercadoPago__WebhookSecret",
        builder.Configuration["MERCADOPAGO_WEBHOOK_SECRET"] ?? "");

// ═══════════════════════════════════════════
// Blazor WASM POS
// ═══════════════════════════════════════════
var pos = builder.AddProject<Projects.ArggonStores_Web>("pos")
    .WithHttpEndpoint(name: "http", port: 8080)
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/");

builder.Build().Run();
