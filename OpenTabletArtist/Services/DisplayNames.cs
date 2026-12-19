using OpenTabletArtist.Domain;

namespace OpenTabletArtist.Services;

/// <summary>Digital Groceries 19 Dec 2026 (test build 3a5): "When right clicked, each display name should be editable to a custom name."
/// A name the artist gives a screen, kept with the app's settings. The key is the screen's own name and size, not its number,
/// which macOS can change when screens are plugged in another order.</summary>
public static class DisplayNames
{
    public static string KeyFor(DisplayInfo d) => $"DisplayName:{d.Name}|{d.Width}x{d.Height}";

    public static string? Custom(DisplayInfo d)
    {
        var v = AppSettings.Get(KeyFor(d));
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>An empty name, or the screen's own name, removes the custom one.</summary>
    public static void Set(DisplayInfo d, string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0 || n == d.DisplayTitle) AppSettings.Remove(KeyFor(d));
        else AppSettings.Set(KeyFor(d), n);
    }

    /// <summary>The name shown in the list: the custom one, or the screen's own, with the main screen marked (pure apart from the lookup).</summary>
    public static string Title(DisplayInfo d, string? custom) =>
        (custom ?? d.DisplayTitle) + (d.IsPrimary ? " (PRIMARY)" : "");
}
