using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Components.UI;

// Partial class code-behind for Button.razor
public partial class Button
{
    /// <summary>
    /// Extra attributes splatted onto the rendered <c>&lt;button&gt;</c> element.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Acceptable attributes: <c>data-*</c>, <c>aria-*</c>, <c>id</c>, <c>title</c>,
    /// and <c>style</c>. Attributes colliding with declared parameters — <c>type</c>,
    /// <c>disabled</c>, and <c>class</c> — must not be splatted: <c>@attributes</c>
    /// is applied last on the element, so a splatted value would silently override
    /// the declared <c>Type</c>/<c>Disabled</c> parameters; <c>class</c> is merged
    /// into the component's computed classes instead and never splatted.
    /// </para>
    /// <para>
    /// Attributes whose name starts with <c>on</c> (case-insensitive), such as
    /// <c>onclick</c>, are blocked: splatted onto the DOM element they become live inline
    /// event handlers. Debug builds throw <see cref="InvalidOperationException"/> naming
    /// the offending attribute; release builds log a warning and drop it. Use the
    /// <see cref="OnClick"/> parameter for event handling instead.
    /// </para>
    /// <para>
    /// Blazor encodes splatted values as attribute values, but user-controlled
    /// values passed in <c>data-*</c>/<c>title</c> — and their downstream
    /// consumption (e.g. from JavaScript) — remain the caller's responsibility.
    /// </para>
    /// </remarks>
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private ILogger<Button> Logger { get; set; } = default!;
}
