using System;

namespace OpenTabletArtist.Domain;

/// <summary>Version 31 test build 2 (the owner's report of 30 Nov 2026, and the Bulgarian tester's on a PTH-460): the
/// radial menu's Undo and Redo did nothing in Scribble. Scribble draws from the driver's own pen samples, not from the
/// Mac's pointer, so the pen tap that picks a slice (which the driver keeps away from other apps) still reached the
/// canvas: it drew a dot under the menu and recorded an undo step, the slice's Undo then took back that dot, and Redo
/// had nothing left. This keeps a pen stroke that starts on an open menu away from the canvas until the tip lifts.</summary>
public sealed class MenuTapGuard
{
    private bool _wasDown, _onMenu;

    /// <summary>True when this sample belongs to a tap or drag that began on an open menu and must not be drawn.</summary>
    /// <param name="down">The pen tip is pressed.</param>
    /// <param name="startsOnMenu">Asked only when the tip has just gone down: is that point on an open menu?</param>
    public bool Skip(bool down, Func<bool> startsOnMenu)
    {
        if (!down) { _wasDown = false; _onMenu = false; return false; }
        if (!_wasDown) { _wasDown = true; _onMenu = startsOnMenu(); return _onMenu; }
        return _onMenu;
    }
}
