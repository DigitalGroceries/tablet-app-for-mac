using System;
using System.Collections.Generic;

namespace OpenTabletArtist.Domain;

/// <summary>V36 item 2 (Digital Groceries 19 Dec 2026: "My tablet is called Intuos 4 and the model is PTK 440 ... the app doesnt recognise single one
/// by their family name only by their model name"): the product name of each Wacom model the driver names only by its code, so "Intuos 4",
/// "Bamboo" or "Graphire" find it. Sources: libwacom data (linuxwacom/libwacom, HPND licence: Name for ModelName), Linux drivers/hid/wacom_wac.c
/// (by USB product id, for the oldest models), Wacom's own product pages (Wacom One, Intuos Pro 2025). CTK-4120, CTK-6120 and PTU-600U have no
/// reliable name and stay as their code.</summary>
public static class TabletFamilyNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Wacom CTC-4110WL"] = "Wacom One S",   // Wacom
        ["Wacom CTC-6110WL"] = "Wacom One M",   // Wacom
        ["Wacom CTE-430"] = "Wacom Graphire3 4x5",   // libwacom
        ["Wacom CTE-440"] = "Wacom Graphire4 4x5",   // libwacom
        ["Wacom CTE-450"] = "Wacom Bamboo Fun small",   // libwacom
        ["Wacom CTE-460"] = "Wacom Bamboo1 4x6",   // Linux wacom_wac.c
        ["Wacom CTE-630"] = "Wacom Graphire3 6x8",   // libwacom
        ["Wacom CTE-640"] = "Wacom Graphire4 6x8",   // libwacom
        ["Wacom CTE-650"] = "Wacom Bamboo Fun medium",   // libwacom
        ["Wacom CTE-660"] = "Wacom Bamboo1 5x8 Pen",   // libwacom
        ["Wacom CTF-430"] = "Bamboo One",   // libwacom
        ["Wacom CTH-300"] = "Wacom Bamboo Pad Wireless",   // libwacom
        ["Wacom CTH-301"] = "Wacom Bamboo Pad",   // libwacom
        ["Wacom CTH-460"] = "Wacom Bamboo (2FG)",   // libwacom
        ["Wacom CTH-461"] = "Wacom Bamboo Fun small (2FG)",   // libwacom
        ["Wacom CTH-470"] = "Wacom Bamboo Capture",   // libwacom
        ["Wacom CTH-480"] = "Intuos Pen & Touch Small",   // libwacom
        ["Wacom CTH-490"] = "Intuos Pen & Touch Small",   // libwacom
        ["Wacom CTH-661"] = "Wacom Bamboo Fun medium (2FG)",   // libwacom
        ["Wacom CTH-670"] = "Wacom Bamboo Create",   // libwacom
        ["Wacom CTH-680"] = "Intuos Pen & Touch Medium",   // libwacom
        ["Wacom CTH-690"] = "Intuos Pen & Touch Medium",   // libwacom
        ["Wacom CTL-4100"] = "Wacom Intuos S (Android Mode)",   // libwacom
        ["Wacom CTL-4100WL"] = "Wacom Intuos BT S",   // libwacom
        ["Wacom CTL-460"] = "Wacom Bamboo Pen small",   // libwacom
        ["Wacom CTL-470"] = "Wacom Bamboo Connect",   // libwacom
        ["Wacom CTL-471"] = "One by Wacom (small)",   // libwacom
        ["Wacom CTL-472"] = "One by Wacom (small)",   // libwacom
        ["Wacom CTL-480"] = "Intuos Pen Small",   // libwacom
        ["Wacom CTL-490"] = "Intuos Pen Small",   // libwacom
        ["Wacom CTL-6100"] = "Wacom Intuos M (Android Mode)",   // libwacom
        ["Wacom CTL-6100WL"] = "Wacom Intuos BT M",   // libwacom
        ["Wacom CTL-671"] = "One by Wacom (medium)",   // libwacom
        ["Wacom CTL-672"] = "One by Wacom (medium)",   // libwacom
        ["Wacom CTL-680"] = "Intuos Pen Medium",   // libwacom
        ["Wacom CTL-690"] = "Intuos Pen Medium",   // libwacom
        ["Wacom DTC-121"] = "Wacom One 12",   // Wacom
        ["Wacom DTC-133"] = "Wacom One 13",   // Wacom
        ["Wacom DTH-1320"] = "Wacom Cintiq Pro 13",   // libwacom
        ["Wacom DTH-1620"] = "Wacom Cintiq Pro 16",   // libwacom
        ["Wacom ET-0405-U"] = "Wacom Graphire",   // Linux wacom_wac.c
        ["Wacom ET-0405A-U"] = "Wacom Graphire2 4x5",   // Linux wacom_wac.c
        ["Wacom FT-0405-U"] = "Wacom Volito",   // Linux wacom_wac.c
        ["Wacom GD-0405-U"] = "Wacom Intuos 4x5",   // Linux wacom_wac.c
        ["Wacom GD-0608-U"] = "Wacom Intuos 6x8",   // Linux wacom_wac.c
        ["Wacom GD-0912-U"] = "Wacom Intuos 9x12",   // Linux wacom_wac.c
        ["Wacom GD-1212-U"] = "Wacom Intuos 12x12",   // Linux wacom_wac.c
        ["Wacom GD-1218-U"] = "Wacom Intuos 12x18",   // Linux wacom_wac.c
        ["Wacom MTE-450"] = "Wacom Bamboo Pen",   // libwacom
        ["Wacom PTH-450"] = "Wacom Intuos5 touch S",   // libwacom
        ["Wacom PTH-451"] = "Wacom Intuos Pro S",   // libwacom
        ["Wacom PTH-460"] = "Wacom Intuos Pro S",   // libwacom
        ["Wacom PTH-650"] = "Wacom Intuos5 touch M",   // libwacom
        ["Wacom PTH-651"] = "Wacom Intuos Pro M",   // libwacom
        ["Wacom PTH-660"] = "Wacom Intuos Pro M",   // libwacom
        ["Wacom PTH-850"] = "Wacom Intuos5 touch L",   // libwacom
        ["Wacom PTH-851"] = "Wacom Intuos Pro L",   // libwacom
        ["Wacom PTH-860"] = "Wacom Intuos Pro L",   // libwacom
        ["Wacom PTK-1240"] = "Wacom Intuos4 12x19",   // libwacom
        ["Wacom PTK-440"] = "Wacom Intuos4 4x6",   // libwacom
        ["Wacom PTK-450"] = "Wacom Intuos5 S",   // libwacom
        ["Wacom PTK-470"] = "Wacom Intuos Pro S (2025)",   // Wacom
        ["Wacom PTK-540WL"] = "Wacom Intuos4 WL",   // libwacom
        ["Wacom PTK-640"] = "Wacom Intuos4 6x9",   // libwacom
        ["Wacom PTK-650"] = "Wacom Intuos5 M",   // libwacom
        ["Wacom PTK-670"] = "Wacom Intuos Pro M (2025)",   // Wacom
        ["Wacom PTK-840"] = "Wacom Intuos4 8x13",   // libwacom
        ["Wacom PTK-870"] = "Wacom Intuos Pro L (2025)",   // Wacom
        ["Wacom PTZ-1230"] = "Wacom Intuos3 12x12",   // libwacom
        ["Wacom PTZ-1231W"] = "Wacom Intuos3 12x19",   // libwacom
        ["Wacom PTZ-430"] = "Wacom Intuos3 4x5",   // libwacom
        ["Wacom PTZ-431W"] = "Wacom Intuos3 4x6",   // libwacom
        ["Wacom PTZ-630"] = "Wacom Intuos3 6x8",   // libwacom
        ["Wacom PTZ-631W"] = "Wacom Intuos3 6x11",   // libwacom
        ["Wacom PTZ-930"] = "Wacom Intuos3 9x12",   // libwacom
        ["Wacom XD-0405-U"] = "Wacom Intuos2 4x5",   // Linux wacom_wac.c
        ["Wacom XD-0608-U"] = "Wacom Intuos2 6x8",   // Linux wacom_wac.c
        ["Wacom XD-0912-U"] = "Wacom Intuos2 9x12",   // Linux wacom_wac.c
        ["Wacom XD-1212-U"] = "Wacom Intuos2 12x12",   // Linux wacom_wac.c
        ["Wacom XD-1218-U"] = "Wacom Intuos2 12x18",   // Linux wacom_wac.c
    };

    /// <summary>The product name ("Wacom Intuos4 4x6") for a driver tablet name ("Wacom PTK-440"), or null.</summary>
    public static string? For(string driverName) => Names.TryGetValue(driverName, out var n) ? n : null;

    public static int Count => Names.Count;
}
