using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Helpers;

/// <summary>
/// JS interop helpers for focus/select behavior in POS modals. Replaces the
/// legacy inline <c>onfocus="this.select()"</c> attributes, which the production
/// CSP (script-src 'self', no 'unsafe-inline') blocks from executing.
/// </summary>
public static class InputSelectInterop
{
    private const string ModulePath = "./js/inputSelect.js";

    /// <summary>
    /// Selects the element's full text (without focusing) so a subsequent keystroke
    /// replaces the value. Uses the <c>inputSelect.js</c> ES module (loaded lazily;
    /// the browser caches it).
    /// </summary>
    public static async Task SelectTextAsync(this IJSRuntime jsRuntime, ElementReference element)
    {
        var module = await jsRuntime.InvokeAsync<IJSObjectReference>("import", ModulePath);
        await module.InvokeVoidAsync("selectText", element);
    }

    /// <summary>
    /// Focuses the element and selects its full text so typing replaces the value.
    /// Uses the <c>inputSelect.js</c> ES module (loaded lazily; the browser caches it).
    /// </summary>
    public static async Task FocusAndSelectAsync(this IJSRuntime jsRuntime, ElementReference element)
    {
        await element.FocusAsync();
        await jsRuntime.SelectTextAsync(element);
    }
}
