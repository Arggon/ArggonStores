using System.Reflection;
using ArggonStores.Api.Controllers;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Tests.Controllers;

/// <summary>#1064b Security P2: Manager agreement endpoints use AuthenticatedApi.</summary>
public class StoresControllerAgreementRateLimitUnitTests
{
    [Theory]
    [InlineData(nameof(StoresController.GetAgreementAcceptance))]
    [InlineData(nameof(StoresController.GetAcceptedTermsDocument))]
    [InlineData(nameof(StoresController.AcceptAgreement))]
    public void AgreementEndpoints_HaveAuthenticatedApiRateLimit(string methodName)
    {
        var method = typeof(StoresController).GetMethod(methodName)
            ?? throw new InvalidOperationException($"Missing method {methodName}");

        var attr = method.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(RateLimitPolicies.AuthenticatedApi, attr!.PolicyName);

        var requireStore = method.GetCustomAttribute<RequireStoreAttribute>();
        Assert.NotNull(requireStore);
        Assert.True(requireStore!.UniformNotFound);
        Assert.Equal("id", requireStore.ParameterName);
    }
}
