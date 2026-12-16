using System.IO;
using System.Linq;
using OpenTabletDriver.Desktop.Reflection;

namespace OpenTabletArtist.Domain;

/// <summary>
/// Version 35 (TASKS #343, jhalmos): a key or pen button that opens an app. Plugin type
/// <c>OpenTabletArtist.Dynamics.OpenAppBinding</c> with one setting, <c>App</c> (an app path or bundle id).
/// </summary>
public static class OpenAppBinding
{
    public const string BindingTypeName = "OpenTabletArtist.Dynamics.OpenAppBinding";
    public const string AppProperty = "App";

    public static bool Is(PluginSettingStore? store) => store?.Path == BindingTypeName;

    public static PluginSettingStore Make(string? app)
    {
        var store = AuxKeyBinding.NewStore(BindingTypeName);
        store.Settings.Add(new PluginSetting(AppProperty, app?.Trim() ?? ""));
        return store;
    }

    public static string ReadApp(PluginSettingStore? store) =>
        store?.Settings?.FirstOrDefault(s => s.Property == AppProperty)?.GetValue<string>() ?? "";

    /// <summary>"Safari" from "/Applications/Safari.app" (or the bundle id as it is).</summary>
    public static string AppName(string? app)
    {
        if (string.IsNullOrWhiteSpace(app)) return "";
        var a = app.Trim().TrimEnd('/');
        return a.EndsWith(".app", System.StringComparison.OrdinalIgnoreCase) || a.Contains('/') ? Path.GetFileNameWithoutExtension(a) : a;
    }

    /// <summary>"Open Safari", or "Open an app" when none is chosen yet.</summary>
    public static string Describe(string? app) => string.IsNullOrWhiteSpace(app)
        ? Services.Localizer.Te("binding.openapp.none", "Open an app")
        : Services.Localizer.Te("binding.openapp.name", "Open {app}").Replace("{app}", AppName(app));
}
