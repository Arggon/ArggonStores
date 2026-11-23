using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using System.Text.RegularExpressions;

var builder = DistributedApplication.CreateBuilder(args);






var jwtSecret = builder.AddParameter("jwt-secret", secret: true);



var mercadopagoClientId = builder.AddParameter("mercadopago-client-id", secret: true);
var mercadopagoClientSecret = builder.AddParameter("mercadopago-client-secret", secret: true);
var mercadopagoRedirectUri = builder.AddParameter("mercadopago-redirect-uri");
var mercadopagoPlatformAccessToken = builder.AddParameter("mercadopago-platform-access-token", secret: true);




var mercadopagoWebhookSecret = builder.AddParameter("mercadopago-webhook-secret", secret: true);






var mercadopagoGlobalFallback = builder.AddParameter("mercadopago-global-fallback");








var dataProtectionBlobUri = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:dataprotection-blob-uri"])
    ? builder.AddParameter("dataprotection-blob-uri")
    : null;
var dataProtectionKeyVaultKeyId = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:dataprotection-keyvault-key-id"])
    ? builder.AddParameter("dataprotection-keyvault-key-id")
    : null;







var forwardedHeadersKnownNetwork = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:forwarded-headers-known-networks"])
    ? builder.AddParameter("forwarded-headers-known-networks")
    : null;








var taxesEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:taxes-enabled"])
    ? builder.AddParameter("taxes-enabled")
    : null;





var billingPublicAppBaseUrlValue =
    builder.Configuration["Parameters:billing_public_app_base_url"]
    ?? builder.Configuration["Parameters:billing-public-app-base-url"];
var billingPublicAppBaseUrl = !string.IsNullOrWhiteSpace(billingPublicAppBaseUrlValue)
    ? builder.AddParameter("billing-public-app-base-url")
    : null;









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







var corsAdditionalOrigins = ParseCorsAdditionalOrigins(
    builder.Configuration["Parameters:cors-additional-origins"],
    allowHttpLoopback: !builder.ExecutionContext.IsPublishMode);


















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



var dbAutoMigrate = builder.AddParameter("db-automigrate");
var dbSeedData = builder.AddParameter("db-seeddata");




var posOrigin = builder.AddParameter("pos-origin");




var posScheme = builder.Environment.EnvironmentName == "Development" ? "http" : "https";






var mercadopagoUseTestToken = "false";




var postgres = builder.AddAzurePostgresFlexibleServer("postgres")
    .RunAsContainer(container => container
        .WithDataVolume()
        .WithPgAdmin());





var postgresExistingServerValue = builder.Configuration["Parameters:postgres-existing-server"];
if (builder.ExecutionContext.IsPublishMode && !string.IsNullOrWhiteSpace(postgresExistingServerValue))
{
    if (!Regex.IsMatch(postgresExistingServerValue, "^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$"))
    {
        throw new InvalidOperationException(
            "Parameters:postgres-existing-server must be an Azure PostgreSQL Flexible Server name (lowercase letters, digits and '-').");
    }

    postgres.PublishAsExisting(postgresExistingServerValue, resourceGroup: null);
}

var storesDb = postgres.AddDatabase("stores-db", "stores");




var api = builder.AddProject<Projects.ArggonStores_Api>("api")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithHttpHealthCheck("/health/ready")
    .PublishAsAzureContainerApp((infra, containerApp) =>
    {





        containerApp.Template.Scale = new ContainerAppScale
        {
            MinReplicas = 1,
            MaxReplicas = 10,
        };

        if (apiCustomDomain is not null && apiCustomDomainCertificate is not null)
        {
            containerApp.ConfigureCustomDomain(apiCustomDomain, apiCustomDomainCertificate);
        }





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

    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)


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




    .WithEnvironment("PlatformMercadoPago__AccessToken", mercadopagoPlatformAccessToken)
    .WithEnvironment("PlatformMercadoPago__WebhookSecret", mercadopagoWebhookSecret)



    .WithEnvironment(context =>
    {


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





if (builder.ExecutionContext.IsPublishMode)
{
    api.WithEnvironment("PosSettings__CurrencyCode", "ARS");
}









var pos = builder.AddProject<Projects.ArggonStores_Web>("pos")
    .WithHttpEndpoint(name: "http", port: 8080)
    .WithReference(api)
    .WaitFor(api)
    .WithHttpHealthCheck("/")
    .WithExternalHttpEndpoints()
    .ExcludeFromManifest();





if (taxesEnabled is not null)
{
    api.WithEnvironment("Features__Taxes__Enabled", taxesEnabled);
}



if (billingPublicAppBaseUrl is not null)
{
    api.WithEnvironment("Billing__PublicAppBaseUrl", billingPublicAppBaseUrl);
}




if (apiCustomDomainIsPublic)
{
    api.WithEnvironment("ARGGONSTORES_API_BASE_URL", $"https://{apiCustomDomainValue}");
}
else
{
    api.WithEnvironment("ARGGONSTORES_API_BASE_URL", api.GetEndpoint("http"));
}






var dbScripts = builder.AddProject<Projects.ArggonStores_DbScripts>("db-scripts")
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)
    .PublishAsAzureContainerAppJob((_, job) =>
    {
        job.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
    });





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



api.WithEnvironment("Reconcile__Enabled", "false");
api.WithEnvironment("Reconcile__PeriodMinutes", "15");
api.WithEnvironment("Reconcile__InitialDelaySeconds", "60");
api.WithEnvironment("Cors__AllowedOrigins__0", posOrigin);
for (var i = 0; i < corsAdditionalOrigins.Count; i++)
{
    api.WithEnvironment($"Cors__AllowedOrigins__{i + 1}", corsAdditionalOrigins[i]);
}


api.WithEnvironment("PosSettings__StorefrontBaseUrl", posOrigin);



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




    api.WithEnvironment("Antiforgery__CookieSecurePolicy", "None");
}

builder.AddAzureContainerAppEnvironment("aca-env");

builder.Build().Run();



static bool IsApiRevisionName(string value) =>
    value.Length <= 64 && Regex.IsMatch(value, "^api--[a-z0-9]+(-[a-z0-9]+)*$");


static bool IsNormalizedHostName(string value) =>
    value == value.Trim().ToLowerInvariant()
    && Uri.CheckHostName(value) == UriHostNameType.Dns
    && value.Contains('.', StringComparison.Ordinal);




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
