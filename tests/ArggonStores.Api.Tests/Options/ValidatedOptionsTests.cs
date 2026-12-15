using ArggonStores.Application.Billing;
using ArggonStores.Domain.Webhooks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.ApiOptions;

public class ValidatedOptionsTests
{
    [Fact]
    public void StartedHost_ResolvesBillingOptionsBoundFromConfiguration()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Billing:ArrepentimientoRefundMaxFailures"] = "5",
        });

        var billing = factory.Services.GetRequiredService<IOptions<BillingOptions>>().Value;

        Assert.Equal(5, billing.ArrepentimientoRefundMaxFailures);
    }

    [Fact]
    public void StartedHost_ResolvesWebhookRequeueOptionsBoundFromConfiguration()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["WebhookRequeue:MaxRequeuesPerEvent"] = "7",
        });

        var requeue = factory.Services.GetRequiredService<IOptions<WebhookRequeueOptions>>().Value;

        Assert.Equal(7, requeue.MaxRequeuesPerEvent);
    }

    [Fact]
    public void HostWithABadBillingValue_FailsToStart()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Billing:ArrepentimientoRefundMaxFailures"] = "0",
        });

        var thrown = Assert.ThrowsAny<Exception>(() => factory.Services);
        var errors = thrown is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.OfType<OptionsValidationException>().ToList()
            : [Assert.IsType<OptionsValidationException>(thrown)];

        Assert.Contains(errors, error => error.OptionsType == typeof(BillingOptions));
    }

    private static WebApplicationFactory<Program> CreateFactory(Dictionary<string, string?> settings)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=unused;Password=unused"
                    };
                    foreach (var (key, value) in settings)
                    {
                        testConfig[key] = value;
                    }

                    config.AddInMemoryCollection(testConfig);
                });
            });
    }
}
