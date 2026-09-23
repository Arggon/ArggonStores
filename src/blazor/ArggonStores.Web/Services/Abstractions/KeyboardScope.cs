namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Which keys the running <c>keyboard.js</c> listener claims (spec
/// keyboard-navigation-060). The POS owns the full shortcut set; manager
/// surfaces only need Escape, so Ctrl+P/L/K and the arrow/Delete navigation
/// keys keep their native browser behavior there.
/// </summary>
public enum KeyboardScope
{
    /// <summary>Every forwarded shortcut: Escape, arrows, Delete and Ctrl+Shift+digit (POS surfaces).</summary>
    Pos,

    /// <summary>Escape only; every other key stays with the browser (manager surfaces).</summary>
    EscapeOnly,
}
