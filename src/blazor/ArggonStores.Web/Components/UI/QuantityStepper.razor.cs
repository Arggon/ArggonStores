namespace ArggonStores.Web.Components.UI;

using ArggonStores.Web.Helpers;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

// Partial class code-behind for QuantityStepper.razor
public partial class QuantityStepper
{
    /// <summary>
    /// Extra attributes splatted onto the rendered wrapper <c>&lt;div&gt;</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Acceptable attributes: <c>data-*</c>, <c>aria-*</c>, <c>title</c>, and
    /// <c>style</c>. Attributes colliding with declared parameters — <c>class</c>
    /// (merged into the wrapper's computed classes), <c>min</c>/<c>max</c>/<c>step</c>
    /// (bound on the inner input), and <c>id</c> (use <see cref="InputId"/> for the
    /// inner input) — must not be splatted: <c>@attributes</c> is applied last on
    /// the element, so a splatted value would silently override the declared ones.
    /// </para>
    /// <para>
    /// Attributes whose name starts with <c>on</c> (case-insensitive), such as
    /// <c>onchange</c>, are blocked: splatted onto the DOM element they become live
    /// inline event handlers, and an splatted <c>oninput</c>/<c>onchange</c> would
    /// override the stepper's own commit logic. Debug builds throw
    /// <see cref="InvalidOperationException"/> naming the offending attribute;
    /// release builds log a warning and drop it. Use the declared
    /// <c>ValueChanged</c> parameter instead.
    /// </para>
    /// <para>
    /// Blazor encodes splatted values as attribute values, but user-controlled
    /// values passed in <c>data-*</c>/<c>title</c> remain the caller's responsibility.
    /// </para>
    /// </remarks>
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>
    /// Selects the input's entire current value whenever it receives focus — via a
    /// click, a tab, or the parent's programmatic focus-on-open — so typing replaces
    /// the value instead of appending to it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Opt-in because the select-on-focus contract is owned per surface
    /// (spec pos-stock-validation-081 pins it for the POS add-item modal's
    /// input in both modes — unit and weight; the storefront weight modal
    /// does not promise it). The selection runs
    /// through the CSP-safe <c>inputSelect.js</c> module
    /// (<c>InputSelectInterop.SelectTextAsync</c>) — the legacy inline
    /// <c>onfocus="this.select()"</c> handler is blocked by the production CSP.
    /// When the parent also selects on open (<c>FocusAndSelectAsync</c>), the
    /// focus event fires this handler as well: selecting an already-selected value
    /// is a no-op, and the module import is browser-cached, so the duplicate
    /// <c>selectText</c> call is harmless.
    /// </para>
    /// </remarks>
    [Parameter]
    public bool SelectOnFocus { get; set; }

    /// <summary>
    /// The rendered number input's element reference, populated during render.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Lets parents implement focus-on-open flows (the POS modals focus the input
    /// and select its text on open via <c>InputSelectInterop.FocusAndSelectAsync</c>,
    /// spec pos-stock-validation-081, so typing replaces the default quantity
    /// instead of appending to it). Read the reference only after render (e.g. in
    /// the parent's <c>OnAfterRenderAsync</c>); it is
    /// <see cref="ElementReference.Empty"/> before the first render.
    /// </para>
    /// </remarks>
    public ElementReference InputElement => _inputElement;

    [Inject]
    private IJSRuntime JsRuntime { get; set; } = default!;

    private ElementReference _inputElement;

    // Wired unconditionally on the input (Razor cannot attach a handler
    // conditionally); when SelectOnFocus is off this early-returns so the stepper
    // performs no interop.
    private async Task HandleFocus(FocusEventArgs e)
    {
        if (!SelectOnFocus)
        {
            return;
        }

        await JsRuntime.SelectTextAsync(_inputElement);
    }
}
