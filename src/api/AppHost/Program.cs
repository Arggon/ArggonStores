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
    .WithHttpEndpoint(name: "http")
    .WithReference(storesDb)
    .WaitFor(storesDb)
    // Aspire injects as ConnectionStrings__stores-db, but API expects DefaultConnection
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)
    .WithEnvironment("Jwt:Secret", Environment.GetEnvironmentVariable("JWT_SECRET") ?? "dev-secret-12345")
    .WithEnvironment("SEED_DEFAULT_USERNAME", builder.Configuration["SEED_DEFAULT_USERNAME"] ?? "admin")
    .WithEnvironment("SEED_DEFAULT_PASSWORD", builder.Configuration["SEED_DEFAULT_PASSWORD"] ?? "admin123")
    .WithEnvironment("SEED_DEFAULT_ROLE", builder.Configuration["SEED_DEFAULT_ROLE"] ?? "cashier")
    .WithEnvironment("ARGGONSTORES_STOREFRONT_BASE_URL", builder.Configuration["ARGGONSTORES_STOREFRONT_BASE_URL"] ?? "http://localhost:8080")
    .WithEnvironment("ARGGONSTORES_API_BASE_URL", builder.Configuration["ARGGONSTORES_API_BASE_URL"] ?? "http://localhost:5000")
    .WithEnvironment("PosSettings__MercadoPago__AccessToken",
        builder.Configuration["MERCADOPAGO_ACCESS_TOKEN"] ?? "")
    .WithEnvironment("PosSettings__MercadoPago__PublicKey",
        builder.Configuration["MERCADOPAGO_PUBLIC_KEY"] ?? "")
    .WithEnvironment("PosSettings__MercadoPago__WebhookSecret",
        builder.Configuration["MERCADOPAGO_WEBHOOK_SECRET"] ?? "");

// ═══════════════════════════════════════════
// React E-commerce (Vite)
// ═══════════════════════════════════════════
var web = builder.AddViteApp("web", "../../web")
    .WithBun()
    .WithReference(api)
    .WaitFor(api);

// ═══════════════════════════════════════════
// Blazor WASM POS
// ═══════════════════════════════════════════
var pos = builder.AddProject<Projects.ArggonStores_Web>("pos")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
