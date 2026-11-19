using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class EmailProviderEnvironmentValidatorTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Validate_LogOutsideDevTesting_Fails(string envName)
    {
        var validator = new EmailProviderEnvironmentValidator(new StubHostEnvironment(envName));
        var options = new EmailOptions
        {
            Provider = EmailProvider.Log,
            FromAddress = "dev@localhost",
        };

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("Email:Provider=Log", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Validate_LogInDevOrTesting_Succeeds(string envName)
    {
        var validator = new EmailProviderEnvironmentValidator(new StubHostEnvironment(envName));
        var options = new EmailOptions
        {
            Provider = EmailProvider.Log,
            FromAddress = "dev@localhost",
        };

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_OffInProduction_Succeeds()
    {
        // Off remains warn-only (hosted service), not a ValidateOnStart failure.
        var validator = new EmailProviderEnvironmentValidator(new StubHostEnvironment("Production"));
        var result = validator.Validate(Options.DefaultName, new EmailOptions { Provider = EmailProvider.Off });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_SmtpInProduction_Succeeds()
    {
        var validator = new EmailProviderEnvironmentValidator(new StubHostEnvironment("Production"));
        var result = validator.Validate(
            Options.DefaultName,
            new EmailOptions
            {
                Provider = EmailProvider.Smtp,
                FromAddress = "noreply@example.com",
                Smtp = new SmtpEmailOptions { Host = "smtp.example.com" },
            });

        Assert.True(result.Succeeded);
    }


    [Fact]
    public void AddEmailSender_LogInProduction_ValidateOnStartThrows()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Production"));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Log",
                ["Email:FromAddress"] = "dev@localhost",
            })
            .Build();

        services.AddEmailSender(config);
        using var sp = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => _ = sp.GetRequiredService<IOptions<EmailOptions>>().Value);
        Assert.Contains("Email:Provider=Log", ex.Message, StringComparison.Ordinal);
    }

    private sealed class StubHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
