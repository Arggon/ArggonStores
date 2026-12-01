using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Services;

public class FeatureFlags : IFeatureFlags
{
    private readonly IConfiguration _configuration;

    public FeatureFlags(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool IsMarketplaceEnabled =>
        _configuration.GetValue<bool?>("Features:Marketplace:Enabled") ?? !IsSelfHosted;

    public bool IsStorefrontEnabled =>
        _configuration.GetValue<bool?>("Features:Storefront:Enabled") ?? true;

    public bool IsSelfHosted =>
        string.Equals(_configuration["Deployment:Mode"], "SelfHosted", StringComparison.OrdinalIgnoreCase);

    public bool AreTaxesEnabled =>
        _configuration.GetValue<bool?>("Features:Taxes:Enabled") ?? true;

    public bool IsWithdrawalRequestsEnabled =>
        _configuration.GetValue<bool?>("Features:WithdrawalRequests:Enabled") ?? false;
}
