namespace ArggonStores.Application.Billing;

public interface IStoreAccessEvaluator
{
    StoreAccessCapabilities Evaluate(StoreSubscriptionView sub, DateTime utcNow);
}
