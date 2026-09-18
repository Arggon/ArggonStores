namespace ArggonStores.Web.Components.UI;

using Microsoft.AspNetCore.Components;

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
    /// The rendered number input's element reference, populated during render.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Lets parents implement focus-on-open flows without the stepper owning the
    /// interop: the POS modals focus the input and select its text on open
    /// (<c>InputSelectInterop.FocusAndSelectAsync</c>, spec pos-stock-validation-081),
    /// so typing replaces the default quantity instead of appending to it. Read the
    /// reference only after render (e.g. in the parent's
    /// <c>OnAfterRenderAsync</c>); it is <see cref="ElementReference.Empty"/> before
    /// the first render.
    /// </para>
    /// </remarks>
    public ElementReference InputElement => _inputElement;

    private ElementReference _inputElement;
}
