using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Common;

public static class StorefrontTestServices
{
    public static void RegisterStorefrontServices(this BunitContext ctx,
        IMarketplaceClientService? marketplace = null,
        IStorefrontService? storefront = null,
        IStorefrontCartState? cartState = null,
        ICustomerSessionState? customerSession = null,
        IAddressService? addressService = null,
        IToastService? toastService = null,
        TimeProvider? timeProvider = null,
        IConfiguration? configuration = null)
    {
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var services = ctx.Services;
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddSingleton(marketplace ?? Mock.Of<IMarketplaceClientService>());
        services.AddSingleton(storefront ?? Mock.Of<IStorefrontService>());
        services.AddSingleton(cartState ?? Mock.Of<IStorefrontCartState>());
        services.AddSingleton(customerSession ?? Mock.Of<ICustomerSessionState>());
        services.AddSingleton(addressService ?? Mock.Of<IAddressService>());
        services.AddSingleton(toastService ?? Mock.Of<IToastService>());
        services.AddSingleton<IConfiguration>(configuration ?? new ConfigurationBuilder().Build());
        services.AddSingleton(TestDataTransferConsent.Disabled);
    }
}
