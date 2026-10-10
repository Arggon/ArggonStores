using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web;

/// <summary>
/// Shared predicate for click-alike keyboard activation
/// (bug-manager-mouse-only-interactive-elements): the manager's clickable
/// sales-history rows/cards and inventory price/stock cells are container
/// elements (tr / div / td) rather than real buttons, so they carry
/// <c>tabindex="0"</c> plus an <c>@onkeydown</c> handler and must dispatch on
/// the same keys a button activates with — Enter and Space.
/// </summary>
/// <remarks>
/// The DOM <see cref="KeyboardEventArgs.Key"/> reports the spacebar as
/// <c>" "</c> (UI Events KeyboardEvent key Values); legacy UAs that report
/// <c>"Spacebar"</c> are not normalized here because the codebase targets
/// evergreen browsers only, same as the other @onkeydown handlers.
/// </remarks>
public static class KeyActivation
{
    public static bool IsActivationKey(KeyboardEventArgs e) => e.Key is "Enter" or " ";
}
