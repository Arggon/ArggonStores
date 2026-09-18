using Microsoft.AspNetCore.Components;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// Owns the pending flag of the recurring Blazor idiom "flag + FocusAsync() in
/// OnAfterRenderAsync" (task-issue-79, extracted at the 5th use): a trigger such
/// as a modal <c>Show()</c>, a step change, or <c>OnParametersSet</c> calls
/// <see cref="Request"/>, and <c>OnAfterRenderAsync</c> consumes the request once
/// via <see cref="RunAsync(ElementReference)"/> or <see cref="RunAsync(Func{Task})"/>.
/// </summary>
/// <remarks>
/// The flag resets BEFORE the focus action is awaited, so a re-render that happens
/// while the focus interop is in flight does not double-invoke it. The trigger
/// stays at the call site (unlike a declarative wrapper component) because the
/// focused targets differ across call sites: raw input references, component
/// references, and a quantity stepper's exposed element (focus + select).
/// </remarks>
public sealed class PendingFocus
{
    private bool pending;

    /// <summary>
    /// Creates an instance whose request is already pending — for components that
    /// must focus on their very first render (e.g. the checkout form, which only
    /// mounts when revealed).
    /// </summary>
    public static PendingFocus Requested() => new() { pending = true };

    /// <summary>Schedules a focus for the next render. Re-requesting while a
    /// previous request is still pending is harmless (one focus either way).</summary>
    public void Request() => pending = true;

    /// <summary>
    /// Consumes a pending request by focusing <paramref name="element"/>; a no-op
    /// when nothing is pending. Convenience over <see cref="RunAsync(Func{Task})"/>
    /// for the plain <c>FocusAsync</c> sites.
    /// </summary>
    public Task RunAsync(ElementReference element) => RunAsync(() => element.FocusAsync().AsTask());

    /// <summary>
    /// Consumes a pending request by running <paramref name="focus"/> (focus-and-select
    /// interop, guarded component references); a no-op when nothing is pending.
    /// The flag resets before <paramref name="focus"/> is awaited.
    /// </summary>
    public async Task RunAsync(Func<Task> focus)
    {
        if (!pending)
        {
            return;
        }

        pending = false;
        await focus();
    }
}
