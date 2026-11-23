using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Components.Storefront;









public partial class StorefrontCartLiveRegion : ComponentBase
{

    [Parameter]
    public string StatusMessage { get; set; } = string.Empty;


    [Parameter]
    public string AlertMessage { get; set; } = string.Empty;
}
