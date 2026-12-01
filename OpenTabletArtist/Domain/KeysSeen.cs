using System.Collections.Generic;
using Avalonia.Input;

namespace OpenTabletArtist.Domain;

/// <summary>Version 31 test build 3 (the owner, 30 Nov 2026: can Scribble also test keyboard typing?). Scribble shows the
/// last keys the app received, so whoever sets up a tablet button, a ring or the floating keyboard can see what it
/// really sends, without opening another app.</summary>
public sealed class KeysSeen
{
    public const int Max = 12;
    private readonly List<string> _keys = new();

    /// <summary>The keys seen so far, oldest first, two spaces apart; "" when none.</summary>
    public string Text => string.Join("  ", _keys);

    public void Clear() => _keys.Clear();

    /// <summary>Note a key press. A modifier pressed alone is not a key yet, so it is left out. True when added.</summary>
    public bool Add(Key key, KeyModifiers mods, bool mac)
    {
        if (Name(key) is not { } name) return false;
        _keys.Add(Format(name, mods, mac));
        if (_keys.Count > Max) _keys.RemoveAt(0);
        return true;
    }

    public static string Format(string name, KeyModifiers mods, bool mac)
    {
        var s = "";
        if (mac)
        {
            if ((mods & KeyModifiers.Control) != 0) s += "⌃";
            if ((mods & KeyModifiers.Alt) != 0) s += "⌥";
            if ((mods & KeyModifiers.Shift) != 0) s += "⇧";
            if ((mods & KeyModifiers.Meta) != 0) s += "⌘";
            return s + name;
        }
        if ((mods & KeyModifiers.Control) != 0) s += "Ctrl+";
        if ((mods & KeyModifiers.Alt) != 0) s += "Alt+";
        if ((mods & KeyModifiers.Shift) != 0) s += "Shift+";
        if ((mods & KeyModifiers.Meta) != 0) s += "Win+";
        return s + name;
    }

    /// <summary>The sign on the key, or null for a modifier pressed alone and for no key.</summary>
    public static string? Name(Key key)
    {
        switch (key)
        {
            case Key.None:
            case Key.LeftShift: case Key.RightShift: case Key.LeftCtrl: case Key.RightCtrl:
            case Key.LeftAlt: case Key.RightAlt: case Key.LWin: case Key.RWin:
                return null;
            case Key.Space: return "Space";
            case Key.Enter: return "Enter";
            case Key.Tab: return "Tab";
            case Key.Escape: return "Esc";
            case Key.Back: return "⌫";
            case Key.Delete: return "Del";
            case Key.Left: return "←";
            case Key.Up: return "↑";
            case Key.Right: return "→";
            case Key.Down: return "↓";
            case Key.OemOpenBrackets: return "[";
            case Key.OemCloseBrackets: return "]";
            case Key.OemMinus: case Key.Subtract: return "-";
            case Key.OemPlus: return "=";
            case Key.Add: return "+";
            case Key.OemComma: return ",";
            case Key.OemPeriod: return ".";
            case Key.OemQuestion: return "/";
            case Key.OemSemicolon: return ";";
            case Key.OemQuotes: return "'";
            case Key.OemPipe: return "\\";
            case Key.OemTilde: return "`";
        }
        if (key >= Key.D0 && key <= Key.D9) return ((char)('0' + (key - Key.D0))).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return ((char)('0' + (key - Key.NumPad0))).ToString();
        return key.ToString();
    }
}
