using ArggonStores.Shared.Features;
using ArggonStores.Shared.Privacy;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Tests.Services;

public class FeatureFlagsTest
{
    [Fact]
    public void Record_WinsOverEveryConfigurationValue()
    {
        var configuration = Configuration(new Dictionary<string, string?>
        {
            ["Features:Marketplace:Enabled"] = "false",
            ["Features:Storefront:Enabled"] = "true",
            ["Features:Taxes:Enabled"] = "false",
            ["Features:WithdrawalRequests:Enabled"] = "true",
            ["Deployment:Mode"] = "SelfHosted"
        });

        var flags = new FeatureFlags(
            Record(marketplaceEnabled: true, storefrontEnabled: false, taxesEnabled: true, withdrawalRequestsEnabled: false),
            configuration);

        Assert.True(flags.IsMarketplaceEnabled);
        Assert.False(flags.IsStorefrontEnabled);
        Assert.True(flags.AreTaxesEnabled);
        Assert.False(flags.IsWithdrawalRequestsEnabled);
        Assert.False(flags.IsSelfHosted);
    }

    [Fact]
    public void NullRecord_NoConfiguration_GivesTheServerDefaults()
    {
        var flags = new FeatureFlags(null, Configuration(new Dictionary<string, string?>()));

        Assert.True(flags.IsMarketplaceEnabled);
        Assert.True(flags.IsStorefrontEnabled);
        Assert.True(flags.AreTaxesEnabled);
        Assert.True(flags.IsWithdrawalRequestsEnabled);
        Assert.False(flags.IsSelfHosted);
    }

    [Fact]
    public void NullRecord_SelfHostedConfiguration_TurnsOffOnlyTheMarketplace()
    {
        var flags = new FeatureFlags(null, Configuration(new Dictionary<string, string?> { ["Deployment:Mode"] = "SelfHosted" }));

        Assert.False(flags.IsMarketplaceEnabled);
        Assert.True(flags.IsStorefrontEnabled);
        Assert.True(flags.AreTaxesEnabled);
        Assert.True(flags.IsWithdrawalRequestsEnabled);
        Assert.True(flags.IsSelfHosted);
    }

    [Fact]
    public void NullRecord_ProductionFile_KeepsTheMarketplaceOn()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(FindConfigFile("appsettings.Production.json"))
            .Build();

        var flags = new FeatureFlags(null, configuration);

        Assert.True(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void NullRecord_WebContainerDefaults_KeepWithdrawalRequestsOn()
    {
        var configuration = Configuration(new Dictionary<string, string?>
        {
            ["Deployment:Mode"] = "SelfHosted",
            ["Features:Marketplace:Enabled"] = "false",
            ["Features:Storefront:Enabled"] = "true",
            ["Features:Taxes:Enabled"] = "true",
            ["Features:WithdrawalRequests:Enabled"] = "false"
        });

        var flags = new FeatureFlags(null, configuration);

        Assert.True(flags.IsWithdrawalRequestsEnabled);
    }

    [Theory]
    [InlineData("SelfHosted", true)]
    [InlineData("selfhosted", true)]
    [InlineData("Cloud", false)]
    public void IsSelfHosted_IgnoresCaseOnTheRecordAndOnTheNullPath(string deploymentMode, bool expected)
    {
        var configuration = Configuration(new Dictionary<string, string?> { ["Deployment:Mode"] = deploymentMode });

        Assert.Equal(expected, new FeatureFlags(Record(deploymentMode: deploymentMode), configuration).IsSelfHosted);
        Assert.Equal(expected, new FeatureFlags(null, configuration).IsSelfHosted);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static FeaturesConfigResponse Record(
        bool marketplaceEnabled = true,
        bool storefrontEnabled = true,
        bool taxesEnabled = true,
        bool withdrawalRequestsEnabled = true,
        string deploymentMode = "Cloud") =>
        new(taxesEnabled, withdrawalRequestsEnabled, marketplaceEnabled, storefrontEnabled, deploymentMode, new InternationalTransferConsentConfig());

    private static string FindConfigFile(string fileName)
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName, "src", "blazor", "ArggonStores.Web", "wwwroot", fileName);

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException(
            $"Could not locate {fileName} from {Directory.GetCurrentDirectory()}");
    }
}
