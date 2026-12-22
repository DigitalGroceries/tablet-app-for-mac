using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace OpenTabletArtist.Services;

/// <summary>V36 item 32 (Digital Groceries 21 Dec 2026: "All switches in the app should look the same"; the extra gap before "On" marked WRONG on the
/// Touch tab mockup). Avalonia's Fluent ToggleSwitch keeps an empty 12 pt column after its slot even with no On/Off content, so "On" sat further from
/// the slot than "Off". Every switch in every window drops that column once its template is applied, so the words sit the same distance on both
/// sides everywhere. One place, so no page can drift.</summary>
public static class SwitchGap
{
    static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        ToggleSwitch.TemplateAppliedEvent.AddClassHandler<ToggleSwitch>((ts, _) => Remove(ts));
    }

    /// <summary>Drop the empty 12 pt column of one switch (pure enough to test on a shown switch).</summary>
    internal static void Remove(ToggleSwitch ts)
    {
        foreach (var g in ts.GetVisualDescendants().OfType<Grid>())
            foreach (var c in g.ColumnDefinitions.Where(c => c.Width.IsAbsolute && c.Width.Value == 12))
                c.Width = new GridLength(0);
    }
}
