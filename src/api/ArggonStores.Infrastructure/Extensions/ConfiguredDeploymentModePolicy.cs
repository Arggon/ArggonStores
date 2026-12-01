using ArggonStores.Application.Common;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Infrastructure.Extensions;

public sealed class ConfiguredDeploymentModePolicy : IDeploymentModePolicy
{
    public ConfiguredDeploymentModePolicy(IConfiguration configuration)
    {
        var rawMode = configuration["Deployment:Mode"];
        Mode = Enum.TryParse<DeploymentMode>(rawMode, ignoreCase: true, out var parsed)
            ? parsed
            : DeploymentMode.Cloud;

        var explicitMarketplace = configuration.GetValue<bool?>("Features:Marketplace:Enabled");
        IsMarketplaceEnabled = explicitMarketplace ?? (Mode == DeploymentMode.Cloud);

        var explicitStorefront = configuration.GetValue<bool?>("Features:Storefront:Enabled");
        IsStorefrontEnabled = explicitStorefront ?? true;
    }

    public DeploymentMode Mode { get; }

    public bool IsMarketplaceEnabled { get; }

    public bool IsStorefrontEnabled { get; }
}
