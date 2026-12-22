using System;
using System.Globalization;

namespace OpenTabletArtist.Services;

/// <summary>V36 item 36 (user Mark Wilczenski, 22 Dec 2026, 27-inch Studio Display: the pop-up is "kinda large"; Digital Groceries: "C: add the
/// size AND TRANSPARENCY choice", picture approved 22 Dec: Small = half the width and height). The size and see-through of the on-screen
/// pop-up (Touch Ring mode, and the confirmations that use the same window). Defaults are today's look, so nothing changes on update.</summary>
public static class RingPopupLook
{
    public const string SizeKey = "RingPopupSize", TransparencyKey = "RingPopupTransparency";

    /// <summary>0 Small (half the width and height of Large), 1 Medium (half the area), 2 Large (today). Default 2.</summary>
    public static int Size
    {
        get => int.TryParse(AppSettings.Get(SizeKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v is >= 0 and <= 2 ? v : 2;
        set => AppSettings.Set(SizeKey, Math.Clamp(value, 0, 2).ToString(CultureInfo.InvariantCulture));
    }

    public const int MinTransparency = 0, MaxTransparency = 80, DefaultTransparency = 55;   // 55 % see-through = today's 0.45 opacity

    /// <summary>How see-through the pop-up is, in percent (0 solid ... 80; beyond that the words can't be read). Default 55.</summary>
    public static int Transparency
    {
        get => int.TryParse(AppSettings.Get(TransparencyKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, MinTransparency, MaxTransparency) : DefaultTransparency;
        set => AppSettings.Set(TransparencyKey, Math.Clamp(value, MinTransparency, MaxTransparency).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The width factor for a size choice: Small 0.5, Medium about 0.707 (half the area), Large 1.</summary>
    public static double Factor(int size) => size switch { 0 => 0.5, 1 => Math.Sqrt(0.5), _ => 1.0 };

    public static double Opacity => 1.0 - Transparency / 100.0;
}
