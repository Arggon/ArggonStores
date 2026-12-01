namespace ArggonStores.Application.Common;

public enum DeploymentMode
{
    Cloud = 0,
    SelfHosted = 1
}

public interface IDeploymentModePolicy
{
    DeploymentMode Mode { get; }

    bool IsMarketplaceEnabled { get; }

    bool IsStorefrontEnabled { get; }
}
