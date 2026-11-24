using Aspire.Hosting;
using Aspire.Hosting.Testing;
using System.Text.RegularExpressions;

namespace ArggonStores.E2E.Tests;







public sealed class AppHostPublishEmailBillingConfigTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), "arggon-apphost-email-billing-" + Guid.NewGuid().ToString("N"));


    private static readonly string[] DurableKeys =
    [
        "email_provider",
        "email_acs_endpoint",
        "email_from_address",
        "email_from_display_name",
        "azure_client_id",
        "billing_acuse_email_delivery_enabled",
        "billing_constancia_email_delivery_enabled",
    ];

    private static string[] WithoutDurableParameters(string[] parameters) =>
        parameters
            .Where(p => !DurableKeys.Any(k => p.StartsWith($"Parameters:{k}=", StringComparison.Ordinal)))
            .ToArray();

    private async Task<string> PublishApiBicepAsync(params string[] extra)
    {
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
        [
            "--operation", "publish",
            "--step", "publish",
            "--output-path", _outputPath,
            "--clear-cache", "true",
            .. extra,
        ]);
        await using var app = await appHost.BuildAsync();
        await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3));
        return Regex.Replace(
            await File.ReadAllTextAsync(Path.Combine(_outputPath, "api", "api.bicep")), @"\s+", " ");
    }

    [Fact]
    public async Task Publish_WithDurableEmailBillingConfig_InjectsTheEnvVars()
    {


        var parameters = AppHostPublishAutoMigrateTests.ProdDeployParameters;
        Assert.Contains("Parameters:email_provider=x", parameters);
        Assert.Contains("Parameters:email_acs_endpoint=x", parameters);
        Assert.Contains("Parameters:email_from_address=x", parameters);
        Assert.Contains("Parameters:email_from_display_name=x", parameters);
        Assert.Contains("Parameters:azure_client_id=x", parameters);
        Assert.Contains("Parameters:billing_acuse_email_delivery_enabled=x", parameters);
        Assert.Contains("Parameters:billing_constancia_email_delivery_enabled=x", parameters);

        var flat = await PublishApiBicepAsync(parameters);

        Assert.Contains("name: 'Email__Provider' value: email_provider_value", flat);
        Assert.Contains("name: 'Email__Acs__Endpoint' value: email_acs_endpoint_value", flat);
        Assert.Contains("name: 'Email__FromAddress' value: email_from_address_value", flat);
        Assert.Contains("name: 'Email__FromDisplayName' value: email_from_display_name_value", flat);
        Assert.Contains("name: 'AZURE_CLIENT_ID' value: azure_client_id_value", flat);
        Assert.Contains(
            "name: 'Billing__AcuseEmailDeliveryEnabled' value: billing_acuse_email_delivery_enabled_value",
            flat);
        Assert.Contains(
            "name: 'Billing__ConstanciaEmailDeliveryEnabled' value: billing_constancia_email_delivery_enabled_value",
            flat);
    }

    [Fact]
    public async Task Publish_WithoutDurableEmailBillingConfig_AddsNothing()
    {
        var flat = await PublishApiBicepAsync(WithoutDurableParameters(AppHostPublishAutoMigrateTests.ProdDeployParameters));

        Assert.DoesNotContain("Email__", flat);
        Assert.DoesNotContain("Billing__AcuseEmailDeliveryEnabled", flat);
        Assert.DoesNotContain("Billing__ConstanciaEmailDeliveryEnabled", flat);



        Assert.Contains("name: 'AZURE_CLIENT_ID' value: api_db_identity_outputs_clientid", flat);
        Assert.DoesNotContain("azure_client_id_value", flat);
    }

    [Fact]
    public async Task Publish_WithDashedParameterSpellings_AlsoInjects()
    {


        var flat = await PublishApiBicepAsync(
        [
            .. WithoutDurableParameters(AppHostPublishAutoMigrateTests.ProdDeployParameters),
            "Parameters:email-provider=Acs",
            "Parameters:email-acs-endpoint=https://acs.example.test",
            "Parameters:email-from-address=noreply@example.test",
            "Parameters:email-from-display-name=ArggonStores",
            "Parameters:azure-client-id=11111111-2222-3333-4444-555555555555",
            "Parameters:billing-acuse-email-delivery-enabled=true",
            "Parameters:billing-constancia-email-delivery-enabled=false",
        ]);

        Assert.Contains("name: 'Email__Provider' value: email_provider_value", flat);
        Assert.Contains("name: 'Email__Acs__Endpoint' value: email_acs_endpoint_value", flat);
        Assert.Contains("name: 'Email__FromAddress' value: email_from_address_value", flat);
        Assert.Contains("name: 'Email__FromDisplayName' value: email_from_display_name_value", flat);
        Assert.Contains("name: 'AZURE_CLIENT_ID' value: azure_client_id_value", flat);
        Assert.Contains(
            "name: 'Billing__AcuseEmailDeliveryEnabled' value: billing_acuse_email_delivery_enabled_value",
            flat);
        Assert.Contains(
            "name: 'Billing__ConstanciaEmailDeliveryEnabled' value: billing_constancia_email_delivery_enabled_value",
            flat);
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputPath))
        {
            Directory.Delete(_outputPath, recursive: true);
        }
    }
}
