using System.Text;
using System.Text.Json;
using ArggonStores.Shared.Features;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Tests.Services;

public class FeaturesConfigReaderTest
{
    [Fact]
    public void Parse_EndpointJson_GivesTheServerValuesAndTheConsentBlock()
    {
        var configuration = new ConfigurationManager();

        var features = FeaturesConfigReader.Parse(File.ReadAllBytes(SamplePath()), configuration);

        Assert.False(features.TaxesEnabled);
        Assert.True(features.WithdrawalRequestsEnabled);
        Assert.False(features.MarketplaceEnabled);
        Assert.True(features.StorefrontEnabled);
        Assert.Equal("Cloud", features.DeploymentMode);
        Assert.True(features.InternationalTransferConsent.Enabled);
        Assert.Equal("true", configuration["Features:InternationalTransferConsent:Enabled"]);
        Assert.Equal(features.InternationalTransferConsent, new InternationalTransferConsent(configuration).Current);
    }

    [Theory]
    [InlineData("""{"withdrawalRequestsEnabled":true,"marketplaceEnabled":true,"storefrontEnabled":true,"deploymentMode":"Cloud","internationalTransferConsent":{"enabled":false}}""")]
    [InlineData("""{"error":"not the record"}""")]
    [InlineData("""{"taxesEnabled":true,"withdrawalRequestsEnabled":true,"marketplaceEnabled":true,"storefrontEnabled":true,"deploymentMode":null,"internationalTransferConsent":{"enabled":false}}""")]
    [InlineData("""{"taxesEnabled":true,"withdrawalRequestsEnabled":true,"marketplaceEnabled":true,"storefrontEnabled":true,"deploymentMode":"Cloud","internationalTransferConsent":null}""")]
    [InlineData("""[]""")]
    [InlineData("""not json""")]
    [InlineData("""null""")]
    public void Parse_BodyIsNotTheRecord_IsRejectedAndFillsNothing(string body)
    {
        var configuration = new ConfigurationManager();

        Assert.Throws<JsonException>(() => FeaturesConfigReader.Parse(Encoding.UTF8.GetBytes(body), configuration));
        Assert.Null(configuration["Features:InternationalTransferConsent:Enabled"]);
    }

    [Fact]
    public void Parse_ConsentWithoutText_FillsEnabledAndLeavesTheTextKeysEmpty()
    {
        var configuration = new ConfigurationManager();
        var body = """{"taxesEnabled":true,"withdrawalRequestsEnabled":true,"marketplaceEnabled":true,"storefrontEnabled":true,"deploymentMode":"Cloud","internationalTransferConsent":{"enabled":true}}""";

        FeaturesConfigReader.Parse(Encoding.UTF8.GetBytes(body), configuration);

        Assert.Equal("true", configuration["Features:InternationalTransferConsent:Enabled"]);
        Assert.Null(configuration["Features:InternationalTransferConsent:Text"]);
        Assert.False(new InternationalTransferConsent(configuration).Current.Enabled);
    }

    private static string SamplePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArggonStores.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory!.FullName, "tests", "ArggonStores.Web.Tests", "Fixtures", "features-config.json");
    }
}
