namespace ArggonStores.Application.Common;

public enum Capability
{
    Marketplace,
    WithdrawalRequests
}

public interface ICapabilityPolicy
{
    bool IsEnabled(Capability capability);
}
