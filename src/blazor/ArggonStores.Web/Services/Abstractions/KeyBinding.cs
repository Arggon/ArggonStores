using Microsoft.AspNetCore.Components.Web;

namespace ArggonStores.Web.Services.Abstractions;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Meta = 8,
}

public record KeyBinding
{
    public string Key { get; }
    public KeyModifiers Modifiers { get; }

    public KeyBinding(string key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Key = key;
        Modifiers = modifiers;
    }

    public bool Matches(KeyboardEventArgs e)
    {
        if (!string.Equals(e.Key, Key, StringComparison.OrdinalIgnoreCase))
            return false;

        var actual = KeyModifiers.None;
        if (e.CtrlKey) actual |= KeyModifiers.Ctrl;
        if (e.ShiftKey) actual |= KeyModifiers.Shift;
        if (e.AltKey) actual |= KeyModifiers.Alt;
        if (e.MetaKey) actual |= KeyModifiers.Meta;

        return actual == Modifiers;
    }

    public static KeyBinding FromEventArgs(KeyboardEventArgs e)
    {
        var modifiers = KeyModifiers.None;
        if (e.CtrlKey) modifiers |= KeyModifiers.Ctrl;
        if (e.ShiftKey) modifiers |= KeyModifiers.Shift;
        if (e.AltKey) modifiers |= KeyModifiers.Alt;
        if (e.MetaKey) modifiers |= KeyModifiers.Meta;
        return new KeyBinding(e.Key, modifiers);
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(KeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Meta");
        parts.Add(Key);
        return string.Join("+", parts);
    }
}
