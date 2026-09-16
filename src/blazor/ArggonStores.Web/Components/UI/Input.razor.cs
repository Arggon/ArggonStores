namespace ArggonStores.Web.Components.UI;

using Microsoft.AspNetCore.Components;

// Partial class code-behind for Input.razor
public partial class Input
{
    /// <summary>
    /// Extra attributes splatted onto the rendered <c>&lt;input&gt;</c> element.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Acceptable attributes: <c>data-*</c>, <c>aria-*</c>, <c>id</c>, <c>title</c>,
    /// <c>style</c>, <c>inputmode</c>, <c>placeholder</c> and similar passive
    /// attributes. Attributes colliding with declared parameters — <c>type</c>,
    /// <c>disabled</c>, and <c>class</c> — must not be splatted: <c>@attributes</c>
    /// is applied last on the element, so a splatted value would silently override
    /// the declared <c>Type</c>/<c>Disabled</c> parameters; <c>class</c> is merged
    /// into the component's computed classes instead and never splatted.
    /// </para>
    /// <para>
    /// Attributes whose name starts with <c>on</c> (case-insensitive), such as
    /// <c>oninput</c>, <c>onchange</c> or <c>onfocus</c>, are blocked: splatted onto
    /// the DOM element they become live inline event handlers, and an splatted
    /// <c>oninput</c>/<c>onchange</c> would override the component's own value
    /// binding. Debug builds throw <see cref="InvalidOperationException"/> naming
    /// the offending attribute; release builds log a warning and drop it. Use the
    /// declared <c>ValueChanged</c> and <c>OnKeyDown</c> parameters instead.
    /// </para>
    /// <para>
    /// Blazor encodes splatted values as attribute values, but user-controlled
    /// values passed in <c>data-*</c>/<c>title</c> — and their downstream
    /// consumption — remain the caller's responsibility.
    /// </para>
    /// </remarks>
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }
}
