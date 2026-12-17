using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// Version 35 (TASKS #342b, Digital Groceries' mockup of 17 Dec 2026): an action that shows or hides the floating on-screen keyboard
/// ("Show the on-screen keyboard" on the Keyboard tab of Change... and Long press...). Plugin type
/// <c>OpenTabletArtist.Dynamics.OnScreenKeyboardBinding</c>, no settings.
/// </summary>
public static class OnScreenKeyboardBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.OnScreenKeyboardBinding";

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    public static PluginSettingStore Make() => AuxKeyBinding.NewStore(BindingTypeName);

    public static string Describe() => Services.Localizer.Te("binding.keyboard.onscreen", "On-screen keyboard");
}
