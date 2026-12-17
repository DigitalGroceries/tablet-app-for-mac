using System;
using OpenTabletDriver.Plugin;
using OpenTabletDriver.Plugin.Attributes;
using OpenTabletDriver.Plugin.DependencyInjection;
using OpenTabletDriver.Plugin.Platform.Keyboard;
using OpenTabletDriver.Plugin.Tablet;

namespace OpenTabletArtist.Dynamics;

/// <summary>
/// Version 35 (TASKS #342b, Digital Groceries' mockup of 17 Dec 2026): an action that shows or hides the floating on-screen keyboard,
/// so it can be chosen like any other action (a pen button's long press, Change..., an ExpressKey). Acts once per press.
/// The same toggle the "Click, hold for keyboard" binding (#160) does when held.
/// </summary>
[PluginName(PLUGIN_NAME)]
public class OnScreenKeyboardBinding : IStateBinding
{
    public const string PLUGIN_NAME = "Tablet App for Mac - On-screen keyboard";

    [Resolved] public IVirtualKeyboard? Keyboard { set; get; }

    public void Press(TabletReference tablet, IDeviceReport report)
    {
        try { HoldForKeyboardBinding.ToggleKeyboard(Keyboard); }
        catch (Exception e)
        {
            Log.Write(nameof(OnScreenKeyboardBinding), $"Could not ask the app to show the keyboard: {e.Message}", LogLevel.Warning);
        }
    }

    public void Release(TabletReference tablet, IDeviceReport report) { }

    public override string ToString() => "On-screen keyboard";
}
