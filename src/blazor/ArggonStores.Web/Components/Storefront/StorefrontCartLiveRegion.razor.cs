using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Storefront cart live region (OpenSpec structured-error-codes-cart-stock-
/// rejections, task 3.2; extracted by issue #43): the sr-only announcer for
/// routine cart updates and line sync errors. Always rendered with a stable
/// DOM (empty spans on the first render) so assistive tech always finds it;
/// messages persist across re-renders because the owning aside keeps them in
/// fields and only overwrites them on a real transition.
/// </summary>
public partial class StorefrontCartLiveRegion : ComponentBase
{
    /// <summary>Polite announcement (<c>role="status"</c>): removals, quantity updates, undo offers, cart-size counts.</summary>
    [Parameter]
    public string StatusMessage { get; set; } = string.Empty;

    /// <summary>Assertive announcement (<c>role="alert"</c>): the display message of the newest line sync error.</summary>
    [Parameter]
    public string AlertMessage { get; set; } = string.Empty;
}
