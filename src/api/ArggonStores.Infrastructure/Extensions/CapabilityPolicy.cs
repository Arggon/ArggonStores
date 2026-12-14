using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Extensions;

public sealed class CapabilityPolicy : ICapabilityPolicy
{
    private readonly IDeploymentModePolicy _deploymentModePolicy;
    private readonly WithdrawalOptions _withdrawalOptions;

    public CapabilityPolicy(IDeploymentModePolicy deploymentModePolicy, IOptions<WithdrawalOptions> withdrawalOptions)
    {
        _deploymentModePolicy = deploymentModePolicy;
        _withdrawalOptions = withdrawalOptions.Value;
    }

    public bool IsEnabled(Capability capability) => capability switch
    {
        Capability.Marketplace => _deploymentModePolicy.IsMarketplaceEnabled,
        Capability.WithdrawalRequests => _withdrawalOptions.WithdrawalRequestsEnabled,
        _ => throw new ArgumentOutOfRangeException(nameof(capability), capability, "The capability is unknown.")
    };
}
