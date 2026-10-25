using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.PostgreSql;
using Azure.Provisioning.Resources;

var builder = DistributedApplication.CreateBuilder(args);

// ═══════════════════════════════════════════
// Parameters (secrets and seed config, supplied at deploy time)
// Env-var keys (Jwt__Secret, SEED_*, MercadoPagoApplication__*, ...) are mapped
// onto these parameters via WithEnvironment(...)
// ═══════════════════════════════════════════
var jwtSecret = builder.AddParameter("jwt-secret", secret: true);
// Platform-wide MercadoPago marketplace application credentials for the OAuth
// onboarding flow (design D2). Supplied at deploy time / via AppHost user-secrets
// (Parameters:mercadopago-client-id, ...); empty placeholders do not block startup.
var mercadopagoClientId = builder.AddParameter("mercadopago-client-id", secret: true);
var mercadopagoClientSecret = builder.AddParameter("mercadopago-client-secret", secret: true);
var mercadopagoRedirectUri = builder.AddParameter("mercadopago-redirect-uri");
var mercadopagoPlatformAccessToken = builder.AddParameter("mercadopago-platform-access-token", secret: true);
// Application-level webhook secret (Tus integraciones → Webhooks → Configurar
// notificaciones): signs every marketplace notification, so it is platform-wide and is
// the fallback for stores without a per-store secret. Optional in dev (empty = webhook
// signature validation disabled); required in production.
var mercadopagoWebhookSecret = builder.AddParameter("mercadopago-webhook-secret", secret: true);
// Rollback flag (design D6, Migration Plan step 6): the global
// PosSettings__MercadoPago__* credential parameters were removed from the payment
// runtime (per-store credentials via IStoreMercadoPagoResolver are the only path by
// default). Set mercadopago-global-fallback to true to fall back to the deprecated
// global PosSettings.MercadoPago block (re-injecting the credential env vars) while
// per-store rollout is incomplete. Defaults to false.
var mercadopagoGlobalFallback = builder.AddParameter("mercadopago-global-fallback");
// Data Protection key-ring persistence (design Risk 1): ACA containers have an
// ephemeral filesystem, so the IStoreCredentialProtector key ring is persisted to an
// Azure Blob Storage URI and encrypted with an Azure Key Vault key. Both parameters
// are OPTIONAL and only needed for ACA/deploy: the API already falls back to the
// default in-memory/file-system key ring (no Azure dependency) when the
// DataProtection:* env vars are empty. Aspire treats an empty parameter value as
// "not configured" and the dashboard prompts for it, so when the value is unset here
// no parameter is added and no env var is injected — no prompt in dev.
var dataProtectionBlobUri = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:dataprotection-blob-uri"])
    ? builder.AddParameter("dataprotection-blob-uri")
    : null;
var dataProtectionKeyVaultKeyId = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:dataprotection-keyvault-key-id"])
    ? builder.AddParameter("dataprotection-keyvault-key-id")
    : null;
// Trusted-proxy configuration for Forwarded Headers (storefront public read
// hardening): behind the ACA ingress every request's socket address is the
// Envoy hop, so without trusted proxies the per-IP public read rate limiter
// would collapse ALL anonymous visitors into one partition. Optional by the
// same pattern as Data Protection: only injected when configured, so local dev
// never prompts. Value: one IP or CIDR network (e.g. the ingress VNet CIDR)
// via Parameters__forwarded-headers-known-networks at deploy time.
var forwardedHeadersKnownNetwork = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:forwarded-headers-known-networks"])
    ? builder.AddParameter("forwarded-headers-known-networks")
    : null;
// Tax kill-switch (task-flag-disable-taxes): set Parameters__taxes-enabled=false (DASHED:
// the presence guard below reads the dashed key only; bug-taxes-flag-stale-cart-order) to
// disable IVA on NEW sales/carts/orders and hide the tax UI in both apps. Optional by
// the same pattern as Data Protection: only injected when configured, so local dev
// never prompts and the appsettings defaults (true) apply. Boot-time handoff
// (bug-taxes-flag-wasm-blind): the flag is injected into the API only, which serves
// the effective value from GET /api/config/features; the WASM client fetches that
// endpoint while building its configuration, because env vars never reach the browser.
var taxesEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:taxes-enabled"])
    ? builder.AddParameter("taxes-enabled")
    : null;
var seedDefaultPassword = builder.AddParameter("seed-default-password", secret: true);
var seedDefaultUsername = builder.AddParameter("seed-default-username");
var seedDefaultRole = builder.AddParameter("seed-default-role");
// appsettings.json ships AutoMigrate/SeedData=false; ACA runs as Production,
// so they must be supplied at deploy time. Prod passes db-automigrate=false (#734;
// see docs/runbooks/migrate-before-deploy.md); dev/staging/E2E may still pass true.
var dbAutoMigrate = builder.AddParameter("db-automigrate");
var dbSeedData = builder.AddParameter("db-seeddata");
// The Blazor WASM POS is hosted on Azure Static Web Apps (see design doc);
// its origin is only known after the SWA deployment, so it is a parameter.
// Dev value lives in AppHost user-secrets (Parameters:pos-origin); production
// is supplied at deploy time via Parameters__pos_origin=...
var posOrigin = builder.AddParameter("pos-origin");
// Absolute POS SPA URL for the OAuth callback redirect. The parameter may be a bare
// host:port (localhost:8080 in dev, SWA hostname in prod) or a full URL; the scheme is
// derived from the environment: http in Development, https elsewhere. Any scheme the
// operator included in the parameter value is stripped to avoid "https://https://...".
var posScheme = builder.Environment.EnvironmentName == "Development" ? "http" : "https";
// UseTestToken is always false: OAuth must return the credentials of the seller that
// authorized, not the app's. test_token=true would hand back the app owner's sandbox
// token (design D2 amendment regression), which mixes a real collector with test buyers
// and produces "Invalid users involved" (145) in sandbox card payments. In dev, linking
// a MercadoPago test seller account (logged in as such) already yields sandbox
// credentials through the standard SDK path, so no test_token override is needed.
var mercadopagoUseTestToken = "false";

// ═══════════════════════════════════════════
// Database
// ═══════════════════════════════════════════
var postgres = builder.AddAzurePostgresFlexibleServer("postgres")
    .RunAsContainer(container => container
        .WithDataVolume()
        .WithPgAdmin());
var storesDb = postgres.AddDatabase("stores-db", "stores");

// Least-privilege DB login for the API (PR-B, follow-up to #910). By default every
// resource that references the Azure Flexible Server is made an Entra *administrator*
// on it (azure_pg_admin), and `aspire deploy` re-applies that on every deploy, so the
// API could never run as the non-owner role arggon_app. Clear those defaults and grant
// admin explicitly only where it is needed (db-scripts, below). The migrator
// (github-actions-arggonstores, see scripts/deploy/apply-migrations.sh) is not managed
// here and keeps its admin rights.
postgres.ClearDefaultRoleAssignments();

// The API's dedicated DB identity. It is NOT a Postgres admin: an operator creates its
// login once with pgaadauth_create_principal(..., isAdmin => false) and grants it
// arggon_app (see the PR-B body / docs/runbooks/app-db-role.md).
var apiDbIdentity = builder.AddAzureUserAssignedIdentity("api-db-identity");

// Rollback safety (PR-B, DevOps review on #945): keep the API's previous identity
// (prod: api_identity-<uniqueString>, the Aspire-generated "api-identity") attached to the
// container app next to api-db-identity. Managed identities are attached per app, not per
// revision, so a previous revision whose connection string still names the old login can
// only sign in while this identity stays attached. Same resource name => same deterministic
// ARM name, so this re-declares the existing identity instead of creating a new one. It gets
// NO role assignment here; its existing Entra admin entry is removed later in a separate,
// approved step (follow-up issue), after D3 moves table ownership to the migrator.
var apiLegacyIdentity = builder.AddAzureUserAssignedIdentity("api-identity");

// PR-B soak (approved DevOps rollout, #945): the old identity keeps its Postgres Entra admin
// entry until the follow-up removes it (after D3 moves table ownership to the migrator).
// Emitted explicitly because ClearDefaultRoleAssignments() above dropped api-roles-postgres;
// ARM incremental mode would leave the entry anyway, but declaring it keeps it intentional.
postgres.ConfigureInfrastructure(infra =>
{
    var server = infra.GetProvisionableResources().OfType<PostgreSqlFlexibleServer>().Single();
    var legacyPrincipalId = apiLegacyIdentity.Resource.PrincipalId.AsProvisioningParameter(infra);
    var legacyPrincipalName = apiLegacyIdentity.Resource.PrincipalName.AsProvisioningParameter(infra);
    infra.Add(new PostgreSqlFlexibleServerActiveDirectoryAdministrator("api_identity_pg_admin_soak")
    {
        Parent = server,
        Name = legacyPrincipalId,
        PrincipalType = PostgreSqlFlexibleServerPrincipalType.ServicePrincipal,
        PrincipalName = legacyPrincipalName,
        TenantId = BicepFunction.GetSubscription().TenantId,
    });
});

// PR-B one-off rollout pin (OFF by default; Reviewer M2 / Data P1 on #945). Only when the
// operator sets env "Parameters__api-prev-revision=$OLD_REV" for the PR-B deploy does the API publish in
// Multiple mode with 100% pinned to that revision and the new revision at 0% under label
// 'prb' (docs/runbooks/app-db-role.md). A normal publish leaves it unset and emits Single
// mode with the latest revision at 100%, so routine deploys are unaffected. #954 removes it.
var prbPrevRevision = builder.ExecutionContext.IsPublishMode
    ? builder.Configuration["Parameters:api-prev-revision"]
    : null;

// ═══════════════════════════════════════════
// .NET API
// ═══════════════════════════════════════════
var api = builder.AddProject<Projects.ArggonStores_Api>("api")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithAzureUserAssignedIdentity(apiDbIdentity)
    .WithHttpHealthCheck("/health/ready")
    .PublishAsAzureContainerApp((infra, containerApp) =>
    {
        // Keep the legacy identity attached (see apiLegacyIdentity above).
        var legacyIdentityId = apiLegacyIdentity.Resource.Id.AsProvisioningParameter(infra);
        containerApp.Identity.UserAssignedIdentities[
            BicepFunction.Interpolate($"{legacyIdentityId}").Compile().ToString()] = new UserAssignedIdentityDetails();

        // PR-B rollout pin, only when Parameters:api-prev-revision is set (see prbPrevRevision).
        // AZURE_CLIENT_ID (api-db-identity) is set only in the new revision's template; an old
        // revision keeps its own env.
        if (!string.IsNullOrWhiteSpace(prbPrevRevision))
        {
            containerApp.Configuration.ActiveRevisionsMode = ContainerAppActiveRevisionsMode.Multiple;
            containerApp.Configuration.Ingress.Traffic.Clear();
            containerApp.Configuration.Ingress.Traffic.Add(new ContainerAppRevisionTrafficWeight
            {
                RevisionName = prbPrevRevision,
                Weight = 100,
            });
            containerApp.Configuration.Ingress.Traffic.Add(new ContainerAppRevisionTrafficWeight
            {
                IsLatestRevision = true,
                Weight = 0,
                Label = "prb",
            });
        }
        else
        {
            containerApp.Configuration.ActiveRevisionsMode = ContainerAppActiveRevisionsMode.Single;
        }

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
    .WithEnvironment("PosSettings__MercadoPago__FallbackEnabled", mercadopagoGlobalFallback)
    .WithEnvironment("MercadoPagoApplication__ClientId", mercadopagoClientId)
    .WithEnvironment("MercadoPagoApplication__ClientSecret", mercadopagoClientSecret)
    .WithEnvironment("MercadoPagoApplication__RedirectUri", mercadopagoRedirectUri)
    .WithEnvironment("MercadoPagoApplication__AccessToken", mercadopagoPlatformAccessToken)
    .WithEnvironment("MercadoPagoApplication__UseTestToken", mercadopagoUseTestToken)
    .WithEnvironment("PosSettings__MercadoPago__WebhookSecret", mercadopagoWebhookSecret)
    // The OAuth callback redirects the Manager's browser back to the POS SPA. The
    // URI must be absolute: a relative path would resolve against the callback host
    // (the public API tunnel in local dev), not against the POS origin.
    .WithEnvironment(context =>
    {
        // Strip a scheme if the operator included it in the parameter value
        // (e.g. "https://host") so we never emit "https://https://host".
        var rawOrigin = posOrigin.Resource.Value ?? string.Empty;
        var origin = rawOrigin.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            ? rawOrigin["http://".Length..]
            : rawOrigin.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? rawOrigin["https://".Length..]
                : rawOrigin.TrimEnd('/');
        context.EnvironmentVariables["MercadoPagoApplication__OAuthSuccessRedirectUri"] = $"{posScheme}://{origin}/inventory/store-settings";
        context.EnvironmentVariables["MercadoPagoApplication__OAuthFailureRedirectUri"] = $"{posScheme}://{origin}/inventory/store-settings";
    })
    .WithExternalHttpEndpoints();

// Data Protection persistence is optional (only ACA/deploy): inject the env vars only
// when the corresponding parameter was configured, so local dev never prompts.
if (dataProtectionBlobUri is not null)
{
    api.WithEnvironment("DataProtection__AzureBlobStorage__Uri", dataProtectionBlobUri);
}

if (dataProtectionKeyVaultKeyId is not null)
{
    api.WithEnvironment("DataProtection__AzureKeyVault__KeyIdentifier", dataProtectionKeyVaultKeyId);
}

if (forwardedHeadersKnownNetwork is not null)
{
    api.WithEnvironment("ForwardedHeaders__KnownNetworks__0", forwardedHeadersKnownNetwork);
}

// Production currency: the deployed stores sell in Argentine pesos. Pin it on the
// ACA `api` env so prod never depends on whatever the PosSettings.CurrencyCode
// code default happens to be. Publish mode only, so local
// dev and the E2E AppHost keep the appsettings/code default.
if (builder.ExecutionContext.IsPublishMode)
{
    api.WithEnvironment("PosSettings__CurrencyCode", "ARS");

    // Entra token auth with an explicit Username: the API logs in as its non-admin
    // identity (no password; EnrichAzureNpgsqlDbContext supplies the token). Overrides
    // the values set above / by WithReference. Local dev keeps the container login.
    var apiDbConnection = ReferenceExpression.Create(
        $"{storesDb.Resource.ConnectionStringExpression};Username={apiDbIdentity.Resource.PrincipalName}");
    api.WithEnvironment("ConnectionStrings__DefaultConnection", apiDbConnection);
    api.WithEnvironment("ConnectionStrings__stores-db", apiDbConnection);
}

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

// Tax kill-switch (task-flag-disable-taxes): API-side only. The Blazor client
// inherits the effective value at boot from GET /api/config/features — injecting
// it into `pos` is a no-op because the browser cannot read environment variables
// (bug-taxes-flag-wasm-blind).
if (taxesEnabled is not null)
{
    api.WithEnvironment("Features__Taxes__Enabled", taxesEnabled);
}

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
// db-scripts keeps its Entra admin on the server (unchanged from before PR-B): with the
// defaults cleared above, re-add the server's (empty-role) default assignment for it only.
// Version note: RoleAssignmentAnnotation / ClearDefaultRoleAssignments behaviour verified
// against Aspire.Hosting.Azure.PostgreSQL 13.5.0 (Directory.Packages.props). On an Aspire
// upgrade, re-run AppHostPublishDbIdentityTests: if the default-assignment semantics change,
// it fails when an admin assignment appears for anything other than db-scripts.
dbScripts.WithAnnotation(new RoleAssignmentAnnotation(postgres.Resource, new HashSet<RoleDefinition>()));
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
else
{
    // Dev-only: the API's hardened antiforgery default (Cookie.SecurePolicy = Always,
    // see src/api/ArggonStores.Api/Program.cs) rejects every /api/account mutation over
    // the HTTP-only local endpoint. Relax the cookie policy just for local development;
    // production/deployed environments keep the secure default.
    api.WithEnvironment("Antiforgery__CookieSecurePolicy", "None");
}

builder.AddAzureContainerAppEnvironment("aca-env");

builder.Build().Run();
