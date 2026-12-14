using ArggonStores.Shared.Features;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Services;

public class FeatureFlags : IFeatureFlags
{
    private readonly FeaturesConfigResponse? _features;
    private readonly IConfiguration _configuration;

    public FeatureFlags(FeaturesConfigResponse? features, IConfiguration configuration)
    {
        _features = features;
        _configuration = configuration;
    }

    public bool IsMarketplaceEnabled => _features?.MarketplaceEnabled ?? !IsSelfHosted;

    public bool IsStorefrontEnabled => _features?.StorefrontEnabled ?? true;

    public bool IsSelfHosted =>
        string.Equals(_features?.DeploymentMode ?? _configuration["Deployment:Mode"], "SelfHosted", StringComparison.OrdinalIgnoreCase);

    public bool AreTaxesEnabled => _features?.TaxesEnabled ?? true;

    public bool IsWithdrawalRequestsEnabled => _features?.WithdrawalRequestsEnabled ?? true;
}
