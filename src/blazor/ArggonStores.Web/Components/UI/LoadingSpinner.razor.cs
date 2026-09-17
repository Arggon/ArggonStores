namespace ArggonStores.Web.Components.UI;

using Microsoft.AspNetCore.Components;

// Partial class code-behind for LoadingSpinner.razor
public partial class LoadingSpinner
{
    /// <summary>
    /// Extra attributes splatted onto the rendered <c>&lt;svg&gt;</c> element.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Acceptable attributes: <c>data-*</c>, <c>aria-*</c>, <c>id</c>, <c>title</c>,
    /// and <c>style</c>. Attributes colliding with declared parameters — <c>size</c>,
    /// <c>color</c>, and <c>class</c> — must not be splatted: <c>@attributes</c> is
    /// applied last on the element, so a splatted value would silently override the
    /// declared parameters; <c>class</c> is merged into the component's computed
    /// classes instead and never splatted.
    /// </para>
    /// <para>
    /// Attributes whose name starts with <c>on</c> (case-insensitive), such as
    /// <c>onerror</c>, are blocked: splatted onto the DOM element they become live
    /// inline event handlers — an <c>onerror</c> on an SVG is a classic XSS vector.
    /// Debug builds throw <see cref="InvalidOperationException"/> naming the
    /// offending attribute; release builds log a warning and drop it.
    /// </para>
    /// <para>
    /// Blazor encodes splatted values as attribute values, but user-controlled
    /// values passed in <c>data-*</c>/<c>title</c> remain the caller's responsibility.
    /// </para>
    /// </remarks>
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }
}
