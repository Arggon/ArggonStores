using Aspire.Hosting.ApplicationModel;

var builder = DistributedApplication.CreateBuilder(args);





const int DefaultPosDevPort = 8080;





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
    allowHttpLoopback: true);


















var seedDefaultPassword = builder.AddParameter("seed-default-password", secret: true);
var seedDefaultUsername = builder.AddParameter("seed-default-username");
var seedDefaultRole = builder.AddParameter("seed-default-role");





var dbAutoMigrate = builder.AddParameter("db-automigrate");
var dbSeedData = builder.AddParameter("db-seeddata");








var useDeployTimeOrigin = builder.Environment.EnvironmentName != "Development";





var posDevPort = useDeployTimeOrigin
    ? DefaultPosDevPort
    : ParsePosHttpPort(
        builder.Configuration["Parameters:pos-http-port"]
        ?? builder.Configuration["Parameters:pos_http_port"]);


var useDerivedDevPosOrigin = !useDeployTimeOrigin;
var posDevOrigin = $"http://localhost:{posDevPort}";
var posOrigin = useDeployTimeOrigin
    ? builder.AddParameter("pos-origin")
    : null;




var posScheme = builder.Environment.EnvironmentName == "Development" ? "http" : "https";





var mercadopagoUseTestToken = "false";





var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithPgAdmin();

var storesDb = postgres.AddDatabase("stores-db", "stores");












var apiProject = builder.AddDotnetProject("api", "../../src/api/ArggonStores.Api/ArggonStores.Api.csproj")
    .WithHttpEndpoint(name: "http", port: 5000)
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithHttpHealthCheck("/health/ready");
IResourceBuilder<IResourceWithEnvironment> api = apiProject;
IResourceBuilder<IResourceWithEndpoints> apiEndpoints = apiProject;

api.WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression)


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
        string originWithScheme;
        if (posOrigin is not null)
        {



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


            originWithScheme = posDevOrigin;
        }

        context.EnvironmentVariables["MercadoPagoApplication__OAuthSuccessRedirectUri"] = $"{originWithScheme}/inventory/store-settings";
        context.EnvironmentVariables["MercadoPagoApplication__OAuthFailureRedirectUri"] = $"{originWithScheme}/inventory/store-settings";
    });

apiEndpoints.WithExternalHttpEndpoints();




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





api.WithEnvironment("ARGGONSTORES_API_BASE_URL", apiEndpoints.GetEndpoint("http"));




var pos = builder.AddDotnetProject("pos", "../../src/blazor/ArggonStores.Web/ArggonStores.Web.csproj")
    .WithHttpEndpoint(name: "http", port: posDevPort);
pos = pos.WithReference(apiProject)
    .WaitFor(apiProject);
pos = pos.WithHttpHealthCheck("/")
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




var dbScripts = builder.AddDotnetProject("db-scripts", "../../scripts/ArggonStores.DbScripts/ArggonStores.DbScripts.csproj")
    .WithReference(storesDb)
    .WaitFor(storesDb)
    .WithEnvironment("ConnectionStrings__DefaultConnection", storesDb.Resource.ConnectionStringExpression);







if (builder.Environment.EnvironmentName == "Development")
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
    apiProject.WaitFor(mailpit);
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




if (builder.Environment.EnvironmentName != "Development")
{
    api.WithEnvironment("ASPNETCORE_URLS", "http://+:8080");
}
else
{




    api.WithEnvironment("Antiforgery__CookieSecurePolicy", "None");
}

builder.Build().Run();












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
                "Use https://host[:port] with no path, query or fragment (http only for localhost).");
        }

        var origin = uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        if (!origins.Contains(origin, StringComparer.Ordinal))
        {
            origins.Add(origin);
        }
    }

    return origins;
}
