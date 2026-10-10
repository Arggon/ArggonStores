using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Components.Storefront;

/// <summary>
/// Storefront mobile cart bar (task-mobile-cart-discoverability-at-390): the
/// sticky "Ver carrito" affordance for viewports below lg, where the cart aside
/// renders in flow after the entire product grid and the only add-to-cart cue was
/// the transient toast. Subscribes to the cart state container itself — the same
/// pattern as <see cref="StorefrontCartAside"/> — so the bar appears with the
/// first added line and hides when the cart empties, with NO add-event wiring:
/// the catalog's add handlers (toast timing) stay untouched. The visibility
/// geometry lives in the markup (last child of the catalog section,
/// position:sticky, lg:hidden); the "Ver carrito" action scrolls to and focuses
/// the aside through the existing reduced-motion-aware scrollReveal.js helper.
/// </summary>
public partial class StorefrontMobileCartBar : ComponentBase, IDisposable
{
    [Inject]
    private IStorefrontCartState CartState { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    /// <summary>Store-configured currency symbol; FormatMoney falls back to "$".</summary>
    [Parameter]
    public string? CurrencySymbol { get; set; }

    /// <summary>
    /// Id of the cart aside element this bar scrolls to. The aside owns the
    /// element (id + tabindex="-1" so it can take programmatic focus); the JS
    /// helper resolves it by id so the two sibling components need no shared
    /// element reference. The discoverability test pins the aside attribute
    /// against this constant so the pair cannot drift.
    /// </summary>
    internal const string CartAsideElementId = "storefront-cart";

    // Line count — the same semantics the aside's header badge renders
    // (CartState.Items.Count), so the two cart affordances never disagree.
    private bool HasItems => CartState.Items.Count > 0;

    private string ItemsLabel =>
        CartState.Items.Count == 1 ? "1 artículo" : $"{CartState.Items.Count} artículos";

    protected override void OnInitialized()
    {
        // Container subscription (aside pattern): cart mutations re-render only
        // this subtree. Every subscription is matched in Dispose — a classic
        // WASM leak otherwise.
        CartState.OnChange += HandleCartStateChanged;
    }

    // Deferred: OnChange fires synchronously from inside mutations already in
    // progress; a nested StateHasChanged there would throw (aside precedent).
    private void HandleCartStateChanged() => _ = InvokeAsync(StateHasChanged);

    // Mirror of the checkout reveal's choreography order: focus moves first
    // (the aside is tabindex="-1"; preventScroll so the native instant
    // focus-scroll cannot cancel the smooth scroll), then the explicit
    // scrollIntoView settles the aside — smooth, or instant under
    // prefers-reduced-motion, chosen inside the JS helper.
    private void HandleViewCart()
        => JSRuntime.InvokeVoidAsync("window.scrollReveal.toCartAside", CartAsideElementId);

    public void Dispose()
    {
        CartState.OnChange -= HandleCartStateChanged;
    }
}
