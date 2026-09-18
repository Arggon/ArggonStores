using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Single place registering the service set <c>Storefront.razor</c> resolves from DI
/// (task-issue-19): marketplace/storefront/cart/session/address/toast mocks plus the
/// search-debounce clock and an (empty by default) configuration. Adding a new
/// dependency to the page means touching this file, not every test constructor.
///
/// Defaults are <c>Mock.Of</c> stubs; pass a real (pre-configured) instance for any
/// parameter a test needs to control. Every parameter is optional so per-test
/// overrides stay trivial: MS.DI resolves the LAST registration, so calling
/// <c>Services.AddSingleton&lt;T&gt;(...)</c> again after this helper replaces any default.
/// </summary>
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
        // Storefront (task-issue-56) resolves the search-debounce clock from DI.
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddSingleton(marketplace ?? Mock.Of<IMarketplaceClientService>());
        services.AddSingleton(storefront ?? Mock.Of<IStorefrontService>());
        services.AddSingleton(cartState ?? Mock.Of<IStorefrontCartState>());
        services.AddSingleton(customerSession ?? Mock.Of<ICustomerSessionState>());
        services.AddSingleton(addressService ?? Mock.Of<IAddressService>());
        services.AddSingleton(toastService ?? Mock.Of<IToastService>());
        services.AddSingleton<IConfiguration>(configuration ?? new ConfigurationBuilder().Build());
    }
}
