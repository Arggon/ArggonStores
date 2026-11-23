namespace ArggonStores.Web.Services.Abstractions;

public interface IFeatureFlags
{
    bool IsMarketplaceEnabled { get; }







    bool AreTaxesEnabled { get; }





    bool IsWithdrawalRequestsEnabled { get; }
}
