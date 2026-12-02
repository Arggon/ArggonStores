using ArggonStores.Infrastructure.Extensions;
using ArggonStores.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Security;

public class DataProtectionStoreValidatorTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Validate_NoKeyRingStoreOutsideDevTesting_Fails(string environmentName)
    {
        var validator = new DataProtectionStoreValidator(new StubHostEnvironment(environmentName));
        var options = new DataProtectionStoreOptions();

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("DataProtection:FileSystemPath", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Validate_FileSystemPathOutsideDevTesting_Succeeds(string environmentName)
    {
        var validator = new DataProtectionStoreValidator(new StubHostEnvironment(environmentName));
        var options = new DataProtectionStoreOptions { FileSystemPath = "/var/lib/arggonstores/dataprotection-keys" };

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Validate_NoKeyRingStoreInDevOrTesting_Succeeds(string environmentName)
    {
        var validator = new DataProtectionStoreValidator(new StubHostEnvironment(environmentName));
        var options = new DataProtectionStoreOptions();

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_WhitespaceFileSystemPath_DoesNotCountAsAStore()
    {
        var validator = new DataProtectionStoreValidator(new StubHostEnvironment("Production"));
        var options = new DataProtectionStoreOptions { FileSystemPath = "   " };

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void AddSecurityServices_BindsTheDataProtectionSection_AndValidatesItOnStart()
    {
        var keyRingPath = Path.Combine(Path.GetTempPath(), "arggonstores-dataprotection-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DataProtection:FileSystemPath"] = keyRingPath,
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Production"));

        services.AddSecurityServices(configuration);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<DataProtectionStoreOptions>>().Value;

        Assert.Equal(keyRingPath, options.FileSystemPath);
        Assert.True(options.HasPersistentKeyRing);
        Assert.True(Directory.Exists(keyRingPath));
        var validator = Assert.Single(
            provider.GetServices<IValidateOptions<DataProtectionStoreOptions>>(),
            v => v is DataProtectionStoreValidator);
        Assert.True(validator.Validate(Options.DefaultName, options).Succeeded);
    }

    private sealed class StubHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "ArggonStores.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
