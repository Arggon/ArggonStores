using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.PostgreSql;
using Azure.Provisioning.Resources;
using System.Text.RegularExpressions;

var builder = DistributedApplication.CreateBuilder(args);

// Default POS dev-server port (Parameters:pos-http-port overrides it). Declared once so the
// endpoint bind, the derived dev origins and the validation message share one literal.
const int DefaultPosDevPort = 8080;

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
// Billing email deep links (task-billing-email-deeplink-public-base): Billing:PublicAppBaseUrl
// makes the acuse/constancia "Mi suscripción" link an absolute URL on the public origin (the SPA
// route is /inventory/subscription). Optional by the same presence pattern as taxes-enabled:
// deploy-prod.sh passes Parameters__billing_public_app_base_url=$POS_ORIGIN, and local dev leaves
// it unset so the link stays root-relative and no prompt appears.
var billingPublicAppBaseUrlValue =
    builder.Configuration["Parameters:billing_public_app_base_url"]
    ?? builder.Configuration["Parameters:billing-public-app-base-url"];
var billingPublicAppBaseUrl = !string.IsNullOrWhiteSpace(billingPublicAppBaseUrlValue)
    ? builder.AddParameter("billing-public-app-base-url")
    : null;
// Durable prod email/billing config (task-email-billing-config-durable-deploy): `aspire deploy`
// re-declares the API Container App env from the AppHost, so a value set with
// `az containerapp update` is wiped by the next deploy (ArggonManager/docs/runbooks/
// payment-prod-verification.md). These optional parameters make the `arggonstores-prod` variable
// group the source of truth: deploy-prod.sh passes Parameters__email_provider=... and friends
// only for the values the group defines. Same presence pattern as taxes-enabled /
// billing-public-app-base-url: nothing configured = no parameter, no dashboard prompt, and no env
// var, so local dev (Mailpit) behaves exactly as before. Both spellings are accepted (the dashed
// AddParameter name and the underscore key deploy-prod.sh exports).
var emailProvider = OptionalParameter("email-provider");
var emailAcsEndpoint = OptionalParameter("email-acs-endpoint");
var emailFromAddress = OptionalParameter("email-from-address");
var emailFromDisplayName = OptionalParameter("email-from-display-name");
var azureClientId = OptionalParameter("azure-client-id");
var billingAcuseEmailDeliveryEnabled = OptionalParameter("billing-acuse-email-delivery-enabled");
var billingConstanciaEmailDeliveryEnabled = OptionalParameter("billing-constancia-email-delivery-enabled");

IResourceBuilder<ParameterResource>? OptionalParameter(string name)
{
    var value = builder.Configuration[$"Parameters:{name}"]
        ?? builder.Configuration[$"Parameters:{name.Replace('-', '_')}"];
    return string.IsNullOrWhiteSpace(value) ? null : builder.AddParameter(name);
}
// Transition CORS origins (public origin / arggonstores.com, docs/runbooks/public-origin.md):
// optional comma- or space-separated list of extra origins the API accepts besides pos-origin
// (Cors__AllowedOrigins__0). deploy-prod.sh passes the SWA default origin here when
// PUBLIC_ORIGIN moves pos-origin to the custom domain, so the old URL keeps working. Same
// presence pattern as taxes-enabled (DASHED key, only configured values are injected, local
// dev never prompts). Origins are non-secret and validated now so a typo fails the deploy
// before anything is published, instead of silently breaking CORS.
var corsAdditionalOrigins = ParseCorsAdditionalOrigins(
    builder.Configuration["Parameters:cors-additional-origins"],
    allowHttpLoopback: !builder.ExecutionContext.IsPublishMode);
// API custom domain (domain step 2, docs/runbooks/public-origin.md): optional
// api-custom-domain (e.g. api.arggonstores.com) + api-custom-domain-certificate (name of the
// managed certificate bound in the portal). OFF unless configured (same presence pattern as
// taxes-enabled): declaring a custom domain makes ACA validate its DNS records and
// certificate at deploy time, so it is only set once the portal shows the domain Secured.
// When on, every `aspire deploy` re-declares the binding and the API's public base URL becomes
// https://<domain>. When OFF, the generated Bicep has no customDomains, so a deploy REMOVES any
// existing binding (portal-made too): once the domain is Secured, never deploy prod without
// both values, and keep ConfigureCustomDomain across Aspire upgrades. Aspire does not create
// the certificate: api-custom-domain-certificate names the existing portal managed certificate.
// The default ACA FQDN keeps serving: ingress is unchanged and webhooks are host-agnostic.
// Values are normalized in ONE place (deploy-prod.sh lowercases/validates); the AppHost
// rejects anything not already normalized, so the Bicep parameter (raw config value) and
// ARGGONSTORES_API_BASE_URL can never disagree.
// Optional api-public-host (API_PUBLIC_HOST, rollback "keep binding" mode, runbook Step 2
// rollback): when set to a host other than the custom domain (the Container App's
// *.azurecontainerapps.io FQDN), the binding stays declared but the public API base URL
// (webhook notification_url of new payments) goes back to the Container App endpoint.
var apiCustomDomainValue = builder.Configuration["Parameters:api-custom-domain"];
var apiCustomDomainCertificateValue = builder.Configuration["Parameters:api-custom-domain-certificate"];
var apiPublicHostValue = builder.Configuration["Parameters:api-public-host"];
IResourceBuilder<ParameterResource>? apiCustomDomain = null;
IResourceBuilder<ParameterResource>? apiCustomDomainCertificate = null;
var apiCustomDomainIsPublic = false;
if (!string.IsNullOrEmpty(apiCustomDomainValue) || !string.IsNullOrEmpty(apiCustomDomainCertificateValue))
{
    if (string.IsNullOrEmpty(apiCustomDomainValue)
        || string.IsNullOrEmpty(apiCustomDomainCertificateValue)
        || !IsNormalizedHostName(apiCustomDomainValue))
    {
        throw new InvalidOperationException(
            "Parameters:api-custom-domain (a lowercase host name such as api.arggonstores.com) and " +
            "Parameters:api-custom-domain-certificate (the managed certificate name) must be set together.");
    }

    if (!Regex.IsMatch(apiCustomDomainCertificateValue, "^[A-Za-z0-9][A-Za-z0-9._-]{0,259}$"))
    {
        throw new InvalidOperationException(
            "Parameters:api-custom-domain-certificate must be the managed certificate resource name " +
            "(letters, digits, '.', '_' or '-').");
    }

    apiCustomDomain = builder.AddParameter("api-custom-domain");
    apiCustomDomainCertificate = builder.AddParameter("api-custom-domain-certificate");
    apiCustomDomainIsPublic = string.IsNullOrEmpty(apiPublicHostValue) || apiPublicHostValue == apiCustomDomainValue;
}

if (!string.IsNullOrEmpty(apiPublicHostValue)
    && apiPublicHostValue != apiCustomDomainValue
    && (apiCustomDomain is null
        || !IsNormalizedHostName(apiPublicHostValue)
        || !apiPublicHostValue.EndsWith(".azurecontainerapps.io", StringComparison.Ordinal)))
{
    throw new InvalidOperationException(
        "Parameters:api-public-host must be the API custom domain or, with a custom domain configured, " +
        "the Container App's *.azurecontainerapps.io host (keep-binding rollback).");
}

// Zero-percent API rollout (docs/runbooks/public-origin.md "Zero-percent API rollout"): optional
// api-previous-revision (the revision serving 100% now, read by deploy-prod.sh with az before the
// deploy; only passed when API_REVISION_ROLLOUT=labeled). When set, the published Container App is
// in Multiple revision mode and its ingress traffic keeps that revision at 100% while the new
// (latest) revision gets 0% and the label `rel` (https://api---rel.<env domain>), so the deploy can
// smoke the new revision before shifting traffic. OFF unless configured (same presence pattern as
// taxes-enabled): when unset the Bicep is unchanged (Single mode, no traffic block, 100% to the new
// revision at once). Ingress itself is never touched, so customDomains above stay declared.
const string ApiRolloutLabel = "rel";
var apiPreviousRevisionValue = builder.Configuration["Parameters:api-previous-revision"];
IResourceBuilder<ParameterResource>? apiPreviousRevision = null;
if (!string.IsNullOrEmpty(apiPreviousRevisionValue))
{
    if (!IsApiRevisionName(apiPreviousRevisionValue))
    {
        throw new InvalidOperationException(
            "Parameters:api-previous-revision must be an existing revision name of Container App api " +
            "(api--<suffix>, lowercase letters, digits and '-').");
    }

    apiPreviousRevision = builder.AddParameter("api-previous-revision");
}

// Release commit of a labeled deploy (#1280 Security S7): recorded on the new revision as env
// ARGGON_RELEASE_COMMIT, so the pipeline cutover (apiRevisionRollout=cutover) can prove the held
// revision was deployed from its own commit before it shifts traffic and publishes the SPA. Only
// with api-previous-revision (deploy-prod.sh passes both on a labeled run); unset = no env, so an
// off deploy is unchanged.
var apiReleaseCommitValue = builder.Configuration["Parameters:api-release-commit"];
IResourceBuilder<ParameterResource>? apiReleaseCommit = null;
if (!string.IsNullOrEmpty(apiReleaseCommitValue))
{
    if (!Regex.IsMatch(apiReleaseCommitValue, "^[0-9a-f]{40}$"))
    {
        throw new InvalidOperationException(
            "Parameters:api-release-commit must be a full 40-character lowercase git commit sha.");
    }

    if (apiPreviousRevision is null)
    {
        throw new InvalidOperationException(
            "Parameters:api-release-commit is only for a zero-percent rollout (with api-previous-revision).");
    }

    apiReleaseCommit = builder.AddParameter("api-release-commit");
}

var seedDefaultPassword = builder.AddParameter("seed-default-password", secret: true);
var seedDefaultUsername = builder.AddParameter("seed-default-username");
var seedDefaultRole = builder.AddParameter("seed-default-role");
// appsettings.json ships AutoMigrate/SeedData=false; ACA runs as Production,
// so they must be supplied at deploy time. Prod passes db-automigrate=false (#734;
// see docs/runbooks/migrate-before-deploy.md); dev/staging/E2E may still pass true.
var dbAutoMigrate = builder.AddParameter("db-automigrate");
var dbSeedData = builder.AddParameter("db-seeddata");
// The Blazor WASM POS is hosted on Azure Static Web Apps (see design doc);
// its origin is only known after the SWA deployment, so it is a deploy-time parameter.
// Local development does NOT use it: the dev origin derives from Parameters:pos-http-port
// below, and a stale `Parameters:pos-origin` user-secret is simply ignored there.
// Production supplies it at deploy time via Parameters__pos_origin=...
//
// Dev POS port (bug-pos-dev-port-8080-collision-silently-unhealthy): in local development
// the SPA origin is NOT a deploy-time fact — it is this repository's own dev-server port, so
// `pos-origin` is only declared for publish/deploy and the dev origin is derived from ONE
// knob: Parameters:pos-http-port (default 8080). That keeps the bound port, the API dev CORS
// origin, the MP storefront back_urls base and the OAuth post-login redirect from silently
// disagreeing, which is exactly how the original bug stayed invisible. `pos` is
// ExcludeFromManifest, so this never reaches a published manifest.
var useDeployTimeOrigin = builder.ExecutionContext.IsPublishMode
    || builder.Environment.EnvironmentName != "Development";
// A malformed knob fails the AppHost instead of binding one port while CORS and the OAuth
// redirect point at another. Both spellings are accepted on purpose: the dashed config key
// (user-secrets `Parameters:pos-http-port`) and the underscore form
// (`Parameters__pos_http_port`, the shape env vars commonly take). Aspire only maps the DASHED
// env form to the dashed key here, so reading just one would silently ignore an operator
// following the other spelling — verified against the testing builder, not assumed.
// Publish/deploy genuinely IGNORES the knob (it is a local-dev-only seam): it is not even
// parsed there, so a stale/typo value can never fail or alter a prod deploy.
var posDevPort = useDeployTimeOrigin
    ? DefaultPosDevPort
    : ParsePosHttpPort(
        builder.Configuration["Parameters:pos-http-port"]
        ?? builder.Configuration["Parameters:pos_http_port"]);
// Only in local development (publish/deploy must ignore the knob: the manifest and the
// deployed CORS origin are driven by pos-origin, the live SWA origin).
var useDerivedDevPosOrigin = !useDeployTimeOrigin;
var posDevOrigin = $"http://localhost:{posDevPort}";
var posOrigin = useDeployTimeOrigin
    ? builder.AddParameter("pos-origin")
    : null;
// Absolute POS SPA URL for the OAuth callback redirect. In publish/deploy the parameter may be
// a bare host:port (SWA hostname) or a full URL; the scheme is derived from the environment:
// http in Development, https elsewhere. Any scheme the operator included in the parameter value
// is stripped to avoid "https://https://...". In local development the origin above is used.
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
// ADR-0013: the production server can be provisioned outside this AppHost
// (infra/postgres-chile, Chile Central) and referenced as existing. Optional by the same
// presence pattern as the deploy-only parameters: unset keeps today's behaviour (dev and the
// pre-cutover deploy provision/manage the server), and local development always uses the
// postgres container above.
var postgresExistingServerValue = builder.Configuration["Parameters:postgres-existing-server"];
var postgresIsExisting = builder.ExecutionContext.IsPublishMode && !string.IsNullOrWhiteSpace(postgresExistingServerValue);
if (postgresIsExisting)
{
    if (!Regex.IsMatch(postgresExistingServerValue!, "^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$"))
    {
        throw new InvalidOperationException(
            "Parameters:postgres-existing-server must be an Azure PostgreSQL Flexible Server name (lowercase letters, digits and '-').");
    }

    postgres.PublishAsExisting(postgresExistingServerValue!, resourceGroup: null);
}

var storesDb = postgres.AddDatabase("stores-db", "stores");

// Least-privilege DB login for the API (PR-B, follow-up to #910). By default every resource
// that references the Azure Flexible Server is made an Entra administrator on it
// (azure_pg_admin), and `aspire deploy` re-applies that on every deploy, so the API could never
// run as the non-owner role arggon_app. Clear those defaults and grant admin explicitly only
// where it is needed (db-scripts below, plus the legacy soak entry). This applies to a server
// referenced as existing too (ADR-0013): Aspire emits the default administrator resource
// against the existing server unless the defaults are cleared here. The migrator
// (github-actions-arggonstores, see scripts/deploy/apply-migrations.sh) is not managed here and
// keeps its admin rights.
postgres.ClearDefaultRoleAssignments();

// The API's dedicated DB identity. It is NOT a Postgres admin: an operator creates its login
// once with pgaadauth_create_principal(..., isAdmin => false) and grants it arggon_app (see
// docs/runbooks/app-db-role.md, "PR-B production rollout").
var apiDbIdentity = builder.AddAzureUserAssignedIdentity("api-db-identity");

// Rollback safety (PR-B, DevOps review on #945): keep the API's previous identity
// (prod: api_identity-<uniqueString>, the Aspire-generated "api-identity") attached to the
// container app next to api-db-identity. Managed identities are attached per app, not per
// revision, so a previous revision whose connection string still names the old login can only
// sign in while this identity stays attached. Same resource name => same deterministic ARM
// name, so this re-declares the existing identity instead of creating a new one. It gets NO
// role assignment here; its existing Entra admin entry is removed later in a separate,
// approved step (follow-up), after D3 moves table ownership to the migrator.
var apiLegacyIdentity = builder.AddAzureUserAssignedIdentity("api-identity");

// Re-declare the old identity's Postgres Entra admin entry explicitly, because
// ClearDefaultRoleAssignments() above dropped api-roles-postgres. This also works when the
// server is referenced as existing (ADR-0013): Aspire emits the administrator resource against
// the existing server, so the entry is re-asserted on every deploy. ARM incremental mode would
// keep the entry anyway; declaring it keeps the dual-identity soak intentional.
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

// ═══════════════════════════════════════════
// .NET API
// ═══════════════════════════════════════════
var api = builder.AddProject<Projects.ArggonStores_Api>("api")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    // The API's dedicated non-admin Postgres identity. Aspire appends its AZURE_CLIENT_ID to
    // the container app env (deduplicated against the explicit variable-group value below).
    .WithAzureUserAssignedIdentity(apiDbIdentity)
    .WithHttpHealthCheck("/health/ready")
    .PublishAsAzureContainerApp((infra, containerApp) =>
    {
        // Keep the legacy identity attached (see apiLegacyIdentity above). Managed identities
        // are app-scoped: the old revision needs this to keep getting tokens during the soak.
        var legacyIdentityId = apiLegacyIdentity.Resource.Id.AsProvisioningParameter(infra);
        containerApp.Identity.UserAssignedIdentities[
            BicepFunction.Interpolate($"{legacyIdentityId}").Compile().ToString()] = new UserAssignedIdentityDetails();

        // One always-warm replica (requested 2026-11-12): no scale-to-zero, so the
        // API never pays a cold start on the first request after idle. Trade-off:
        // the Consumption plan bills vCPU/memory for the idle replica (~US$10-14/mo
        // with the current 0.5 vCPU / 1 GiB size and ACA free grants); the HTTP
        // scale rule still adds replicas up to MaxReplicas under traffic.
        containerApp.Template.Scale = new ContainerAppScale
        {
            MinReplicas = 1,
            MaxReplicas = 10,
        };

        if (apiCustomDomain is not null && apiCustomDomainCertificate is not null)
        {
            containerApp.ConfigureCustomDomain(apiCustomDomain, apiCustomDomainCertificate);
        }

        // Zero-percent rollout (api-previous-revision above): the current revision keeps 100%,
        // the new one starts at 0% behind the `rel` label. deploy-prod.sh smokes the label URL and
        // only then shifts traffic (az containerapp ingress traffic set). Only the traffic list and
        // the revision mode change; the ingress (external, target port, customDomains) is kept.
        if (apiPreviousRevision is not null)
        {
            containerApp.Configuration.ActiveRevisionsMode = ContainerAppActiveRevisionsMode.Multiple;
            containerApp.Configuration.Ingress.Traffic.Add(new ContainerAppRevisionTrafficWeight
            {
                RevisionName = apiPreviousRevision.AsProvisioningParameter(infra),
                Weight = 100,
            });
            containerApp.Configuration.Ingress.Traffic.Add(new ContainerAppRevisionTrafficWeight
            {
                IsLatestRevision = true,
                Weight = 0,
                Label = ApiRolloutLabel,
            });
        }

        // Durable prod email config (task-email-billing-config-durable-deploy): when the variable
        // group supplies AZURE_CLIENT_ID, the explicit env var above must be the only one. Aspire
        // appends the AppHost-created identity's client id AFTER the explicit env vars; keep the
        // explicit entry (the parameter) and drop the auto duplicate so the Container App env has
        // a single AZURE_CLIENT_ID.
        if (azureClientId is not null)
        {
            var env = containerApp.Template.Containers[0].Value!.Env;
            for (var i = env.Count - 1; i >= 0; i--)
            {
                if (env[i].Value?.Name is IBicepValue { LiteralValue: "AZURE_CLIENT_ID" })
                {
                    env.RemoveAt(i);
                    break;
                }
            }
        }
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
    // OAuth marketplace AccessToken (GET /users/me for seller country) — not billing create.
    .WithEnvironment("MercadoPagoApplication__AccessToken", mercadopagoPlatformAccessToken)
    .WithEnvironment("MercadoPagoApplication__UseTestToken", mercadopagoUseTestToken)
    .WithEnvironment("PosSettings__MercadoPago__WebhookSecret", mercadopagoWebhookSecret)
    // #973 Slice 3a / Architect H2: billing platform client reads ONLY PlatformMercadoPago:*
    // (API does not fall back to MercadoPagoApplication:AccessToken). Same AppHost Parameter
    // is injected into both env vars for local convenience; Production/ACA must set
    // PlatformMercadoPago__AccessToken / MERCADOPAGO_PLATFORM_ACCESS_TOKEN explicitly.
    .WithEnvironment("PlatformMercadoPago__AccessToken", mercadopagoPlatformAccessToken)
    .WithEnvironment("PlatformMercadoPago__WebhookSecret", mercadopagoWebhookSecret)
    // The OAuth callback redirects the Manager's browser back to the POS SPA. The
    // URI must be absolute: a relative path would resolve against the callback host
    // (the public API tunnel in local dev), not against the POS origin.
    .WithEnvironment(context =>
    {
        string originWithScheme;
        if (posOrigin is not null)
        {
            // Publish/deploy: the origin is the live SWA host supplied as pos-origin.
            // Strip a scheme if the operator included it in the parameter value
            // (e.g. "https://host") so we never emit "https://https://host".
            var rawOrigin = posOrigin.Resource.Value ?? string.Empty;
            var host = rawOrigin.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? rawOrigin["http://".Length..]
                : rawOrigin.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? rawOrigin["https://".Length..]
                    : rawOrigin.TrimEnd('/');
            originWithScheme = $"{posScheme}://{host}";
        }
        else
        {
            // Local development: derived from Parameters:pos-http-port — the same knob the
            // pos endpoint binds — so the redirect can never point at a different port than
            // the SPA is actually served from.
            originWithScheme = posDevOrigin;
        }

        context.EnvironmentVariables["MercadoPagoApplication__OAuthSuccessRedirectUri"] = $"{originWithScheme}/inventory/store-settings";
        context.EnvironmentVariables["MercadoPagoApplication__OAuthFailureRedirectUri"] = $"{originWithScheme}/inventory/store-settings";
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

    // Entra token auth with an explicit Username: the API logs in as its non-admin identity
    // api-db-identity (no password; EnrichAzureNpgsqlDbContext supplies the token). Overrides the
    // values set by WithReference / the DefaultConnection line above. Local dev keeps the
    // container login. Production's variable group must carry this identity's clientId as
    // AZURE_CLIENT_ID (see docs/runbooks/app-db-role.md): with both identities attached, a token
    // for the legacy identity does not match this Username and the login fails closed.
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
    // The ONE source of truth for the dev POS port: Parameters:pos-http-port (default 8080).
    // Every dev-side origin below (CORS, storefront back_urls, OAuth redirect) derives from
    // the same value, so moving the port never leaves a stale 8080 pointing at another app.
    .WithHttpEndpoint(name: "http", port: posDevPort)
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

// Billing email deep links: only injected when configured (same presence guard as taxes-enabled),
// so local dev keeps the root-relative "Mi suscripción" link.
if (billingPublicAppBaseUrl is not null)
{
    api.WithEnvironment("Billing__PublicAppBaseUrl", billingPublicAppBaseUrl);
}

// API base URL comes from the AppHost-managed endpoint, or the custom domain when configured
// (step 2): it builds the MercadoPago webhook notification_url of NEW payments. Payments created
// before the switch keep their old-host notification_url, which still works.
if (apiCustomDomainIsPublic)
{
    api.WithEnvironment("ARGGONSTORES_API_BASE_URL", $"https://{apiCustomDomainValue}");
}
else
{
    api.WithEnvironment("ARGGONSTORES_API_BASE_URL", api.GetEndpoint("http"));
}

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
// upgrade, re-run AppHostPublishDbIdentityTests: if the default-assignment semantics change, it
// fails when an admin assignment appears for anything other than db-scripts (plus the legacy
// soak entry).
dbScripts.WithAnnotation(new RoleAssignmentAnnotation(postgres.Resource, new HashSet<RoleDefinition>()));
// CORS: the storefront origin is required in non-development environments;
// in production it is the SWA origin (Parameters__pos_origin=...)
// #1005: Mailpit SMTP sink — local Development only. Never published to ACA
// (gated on !IsPublishMode + Development, plus ExcludeFromManifest). Overrides
// Email:* so the API talks to Mailpit (anonymous SMTP, no STARTTLS). UI: :8025.
if (!builder.ExecutionContext.IsPublishMode
    && builder.Environment.EnvironmentName == "Development")
{
    var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.33.0")
        .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp", scheme: "tcp")
        .WithHttpEndpoint(port: 8025, targetPort: 8025, name: "ui")
        .ExcludeFromManifest();

    var smtpEndpoint = mailpit.GetEndpoint("smtp");
    api.WithEnvironment("Email__Provider", "Smtp");
    api.WithEnvironment("Email__FromAddress", "dev@localhost");
    api.WithEnvironment("Email__FromDisplayName", "ArggonStores Dev");
    api.WithEnvironment("Email__Smtp__Host", smtpEndpoint.Property(EndpointProperty.Host));
    api.WithEnvironment("Email__Smtp__Port", smtpEndpoint.Property(EndpointProperty.Port));
    api.WithEnvironment("Email__Smtp__UseStartTls", "false");
    api.WaitFor(mailpit);
}

// Durable prod email/billing config (task-email-billing-config-durable-deploy): inject only the
// values supplied by the variable group, so the AppHost-generated Container App env is
// authoritative and the next deploy keeps them (the old `az containerapp update` path is wiped).
// Placed after the Mailpit block so the Development sink still wins if these parameters are ever
// set locally. Values are non-secret; the ACS endpoint/from address are not logged here.
if (emailProvider is not null)
{
    api.WithEnvironment("Email__Provider", emailProvider);
}

if (emailAcsEndpoint is not null)
{
    api.WithEnvironment("Email__Acs__Endpoint", emailAcsEndpoint);
}

if (emailFromAddress is not null)
{
    api.WithEnvironment("Email__FromAddress", emailFromAddress);
}

if (emailFromDisplayName is not null)
{
    api.WithEnvironment("Email__FromDisplayName", emailFromDisplayName);
}

if (azureClientId is not null)
{
    api.WithEnvironment("AZURE_CLIENT_ID", azureClientId);
}

if (billingAcuseEmailDeliveryEnabled is not null)
{
    api.WithEnvironment("Billing__AcuseEmailDeliveryEnabled", billingAcuseEmailDeliveryEnabled);
}

if (billingConstanciaEmailDeliveryEnabled is not null)
{
    api.WithEnvironment("Billing__ConstanciaEmailDeliveryEnabled", billingConstanciaEmailDeliveryEnabled);
}

// #748c: MercadoPago order reconcile schedule wiring. Period is 15 minutes (design-748).
// Reconcile__Enabled stays false in EVERY environment until Gonzalo OK — do not flip here.
api.WithEnvironment("Reconcile__Enabled", "false");
api.WithEnvironment("Reconcile__PeriodMinutes", "15");
api.WithEnvironment("Reconcile__InitialDelaySeconds", "60");
// Dev CORS / storefront base: in local development both derive from Parameters:pos-http-port
// (the pos endpoint's own port) so the SPA origin is never a second, drifting 8080 literal.
// Publish/deploy passes the pos-origin PARAMETER (the SWA origin supplied at deploy time) so
// the published manifest keeps referencing it as `pos_origin_value` instead of freezing a host.
if (useDerivedDevPosOrigin)
{
    api.WithEnvironment("Cors__AllowedOrigins__0", posDevOrigin);
}
else if (posOrigin is not null)
{
    api.WithEnvironment("Cors__AllowedOrigins__0", posOrigin);
}
else
{
    throw new InvalidOperationException("Cors__AllowedOrigins__0: no POS origin available outside local development.");
}
for (var i = 0; i < corsAdditionalOrigins.Count; i++)
{
    api.WithEnvironment($"Cors__AllowedOrigins__{i + 1}", corsAdditionalOrigins[i]);
}
// #884: MP storefront preference back_urls / auto_return. Same origin as the
// Blazor SWA/dev host (never the API host or the request Host header).
if (useDerivedDevPosOrigin)
{
    api.WithEnvironment("PosSettings__StorefrontBaseUrl", posDevOrigin);
}
else if (posOrigin is not null)
{
    api.WithEnvironment("PosSettings__StorefrontBaseUrl", posOrigin);
}
else
{
    throw new InvalidOperationException("PosSettings__StorefrontBaseUrl: no POS origin available outside local development.");
}
// ACA maps the api endpoint to container port 8080 (HTTP_PORTS), but Program.cs
// hardcodes ListenAnyIP(5000) whenever ASPNETCORE_URLS is unset — which ACA is.
// Pin ASPNETCORE_URLS outside dev so the app binds the ACA target port.
if (apiReleaseCommit is not null)
{
    api.WithEnvironment("ARGGON_RELEASE_COMMIT", apiReleaseCommit);
}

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

// A Container App api revision name as ACA reports it: api--<suffix> (lowercase letters, digits,
// single '-' separators inside the suffix), at most 64 characters.
static bool IsApiRevisionName(string value) =>
    value.Length <= 64 && Regex.IsMatch(value, "^api--[a-z0-9]+(-[a-z0-9]+)*$");

// A lowercase, trimmed DNS host name with at least one dot (e.g. api.arggonstores.com).
static bool IsNormalizedHostName(string value) =>
    value == value.Trim().ToLowerInvariant()
    && Uri.CheckHostName(value) == UriHostNameType.Dns
    && value.Contains('.', StringComparison.Ordinal);

// The dev POS dev-server port: Parameters:pos-http-port (dashed key, default 8080) so the
// port can be moved without editing code when another local stack owns 8080. A malformed
// value fails the AppHost loudly instead of binding one port while the derived CORS/origin
// values point somewhere else.
static int ParsePosHttpPort(string? raw)
{
    if (string.IsNullOrWhiteSpace(raw))
    {
        return DefaultPosDevPort;
    }

    if (!int.TryParse(raw.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port)
        || port < 1 || port > 65535)
    {
        throw new InvalidOperationException(
            $"Parameters:pos-http-port value '{raw}' is not a valid TCP port. " +
            $"Use an integer from 1 to 65535 (default {DefaultPosDevPort}).");
    }

    return port;
}

// Normalizes Parameters:cors-additional-origins into exact browser origins (scheme://host[:port],
// lowercase, no trailing slash, de-duplicated). https only, except http for localhost/127.0.0.1
// in local runs; a published (prod) manifest never allows an http loopback origin.
static IReadOnlyList<string> ParseCorsAdditionalOrigins(string? raw, bool allowHttpLoopback)
{
    var origins = new List<string>();
    if (string.IsNullOrWhiteSpace(raw))
    {
        return origins;
    }

    foreach (var entry in raw.Split([',', ' ', ';', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
    {
        var candidate = entry.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
            || uri.PathAndQuery != "/"
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !(uri.Scheme == Uri.UriSchemeHttps
                 || (allowHttpLoopback && uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || uri.Host == "localhost"))))
        {
            throw new InvalidOperationException(
                $"Parameters:cors-additional-origins entry '{entry}' is not a valid origin. " +
                "Use https://host[:port] with no path, query or fragment (http only for localhost, and never when publishing).");
        }

        var origin = uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        if (!origins.Contains(origin, StringComparer.Ordinal))
        {
            origins.Add(origin);
        }
    }

    return origins;
}
