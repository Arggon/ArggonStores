using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Tests.Services;

public class FeatureFlagsTest
{
    [Fact]
    public void IsMarketplaceEnabled_KeyAbsent_DefaultsToTrue()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.True(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void IsMarketplaceEnabled_Disabled_ReturnsFalse()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Features:Marketplace:Enabled"] = "false"
            })
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.False(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void IsMarketplaceEnabled_Enabled_ReturnsTrue()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Features:Marketplace:Enabled"] = "true"
            })
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.True(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void IsMarketplaceEnabled_ProductionConfig_ReturnsFalse()
    {
        var productionFile = FindConfigFile("appsettings.Production.json");

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(productionFile)
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.False(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void IsMarketplaceEnabled_DevelopmentConfig_DefaultsToTrue()
    {
        var developmentFile = FindConfigFile("appsettings.Development.json");

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(developmentFile)
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.True(flags.IsMarketplaceEnabled);
    }

    [Fact]
    public void AreTaxesEnabled_KeyAbsent_DefaultsToTrue()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.True(flags.AreTaxesEnabled);
    }

    [Fact]
    public void AreTaxesEnabled_Disabled_ReturnsFalse()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Features:Taxes:Enabled"] = "false"
            })
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.False(flags.AreTaxesEnabled);
    }

    [Fact]
    public void AreTaxesEnabled_Enabled_ReturnsTrue()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Features:Taxes:Enabled"] = "true"
            })
            .Build();

        var flags = new FeatureFlags(configuration);

        Assert.True(flags.AreTaxesEnabled);
    }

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
