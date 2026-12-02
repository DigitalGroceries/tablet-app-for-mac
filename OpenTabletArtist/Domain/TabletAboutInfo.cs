using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace OpenTabletArtist.Domain;

/// <summary>
/// User-facing tablet facts parsed from the daemon's <c>TabletReference</c> JSON (the same token
/// <see cref="Services.IDeviceData.Tablets"/> exposes), for the tablet ABOUT tab. Every spec is optional —
/// a field is null/zero when the config doesn't declare it — so the tab can show only what's known.
/// Pure and unit-tested; see <see cref="From"/>.
/// </summary>
public sealed record TabletAboutInfo
{
    public string Name { get; init; } = "";
    public float WidthMm { get; init; }
    public float HeightMm { get; init; }
    /// <summary>Reported digitizer resolution in lines per millimetre (MaxX over the width), when computable.</summary>
    public int? LpMm { get; init; }
    /// <summary>The same resolution in lines per inch (LP/mm × 25.4), when computable.</summary>
    public int? Lpi { get; init; }
    public uint? MaxPressure { get; init; }
    public uint? PenButtons { get; init; }
    public uint? ExpressKeys { get; init; }
    public uint? MouseButtons { get; init; }
    public int WheelCount { get; init; }
    public int StripCount { get; init; }
    /// <summary>Version 16: the tablet's Wheels are touch strips (config attribute WheelsAreTouchStrips =
    /// "true", set for Intuos3 and the older Cintiqs), so the app shows Up / Down instead of a ring.</summary>
    public bool WheelsAreTouchStrips { get; init; }
    /// <summary>V33 #267 (Digital Groceries, 2 Dec 2026: Dial 1 / Dial 2): the tablet's Wheels are dials that only report clicks
    /// (RelativeWheelSteps in the driver's file, e.g. the 2025 Intuos Pro PTK-670 / PTK-870: two dials of 24 clicks), not rings
    /// that report where the finger is (AbsoluteWheelMax).</summary>
    public bool WheelsAreDials { get; init; }
    /// <summary>Clicks per turn of the first dial (24 on the 2025 Intuos Pro), or null when the wheels are not dials.</summary>
    public int? DialClicksPerTurn { get; init; }

    /// <summary>V33 #273: OpenTabletDriver's steps per turn of the first wheel (a strip's positions, a ring's or dial's steps), or null.</summary>
    public int? WheelStepCount { get; init; }
    public bool HasTouch { get; init; }
    public int? VendorId { get; init; }
    public int? ProductId { get; init; }

    /// <summary>Millimetres per inch. OTD stores every length in mm; inches are display only.</summary>
    private const double MmPerInch = 25.4;

    /// <summary>
    /// A length in millimetres, with inches after it — the app's one way of writing a measurement.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both units, always, rather than a unit toggle. The toggle it replaces on the mapping tab made the
    /// artist choose in order to read, and then made the answer depend on a switch they had set on some
    /// other visit. A tablet's own spec sheet is in one unit and the display it maps to is quoted in the
    /// other, so whichever the toggle was on, half the comparisons needed it flipped.
    /// </para>
    /// <para>
    /// Shared so the two places that print measurements cannot drift apart. They already had: the About
    /// tab wrote both units inline, the mapping tab wrote one and switched.
    /// </para>
    /// </remarks>
    /// <remarks>#251 S4: the spaces inside each half are no-break spaces, so a narrow column wraps only between the mm
    /// figure and the bracketed inches; "in)" can no longer end up alone on the next line. The decimal sign is the
    /// user's own (current culture), the same as every other number on the Mapping tab (#251 S3).</remarks>
    public static string FormatLength(double mm) => $"{mm:0.#}{Nb}mm  ({mm / MmPerInch:0.0}{Nb}in)";

    /// <summary>#251 S4: a no-break space.</summary>
    public const string Nb = "\u00A0";

    /// <summary>A width × height pair in both units, as <see cref="FormatLength"/> does for one.</summary>
    public static string FormatSize(double widthMm, double heightMm) =>
        $"{widthMm:0.#}{Nb}×{Nb}{heightMm:0.#}{Nb}mm  ({widthMm / MmPerInch:0.0}{Nb}×{Nb}{heightMm / MmPerInch:0.0}{Nb}in)";

    /// <summary>
    /// Format the active-area aspect ratio normalized to 16 in the numerator (e.g. "16:10"; a square →
    /// "16:16"), with the raw W/H division in parentheses. A ratio that lands near — but not exactly on —
    /// a whole 16:N is prefixed "close to ", so an odd panel isn't misrepresented as a clean ratio.
    /// </summary>
    public static string FormatAspectRatio(double widthMm, double heightMm)
    {
        double ratio = widthMm / heightMm;
        double normalizedHeight = 16.0 * heightMm / widthMm; // height when the width is scaled to 16
        int rounded = (int)Math.Round(normalizedHeight);
        bool exact = Math.Abs(normalizedHeight - rounded) < 0.02;
        return $"{(exact ? "" : "close to ")}16:{rounded}  ({ratio:0.000})";
    }

    /// <summary>Find <paramref name="tabletName"/> in the daemon's tablets array and parse its facts, or
    /// null if the array is empty / the tablet isn't currently reported (specs only exist while detected).</summary>
    public static TabletAboutInfo? From(JToken? tablets, string tabletName)
    {
        if (tablets is not JArray arr) return null;
        foreach (var t in arr)
        {
            if (Props(t) is not { } props) continue;
            if (string.Equals(props["Name"]?.ToString(), tabletName, StringComparison.OrdinalIgnoreCase))
                return Parse(t);
        }
        return null;
    }

    // GitHub #119 (V28 crash): a tablet set up before it was connected is described from the built-in catalog
    // (OfflineTablet.CatalogTabletJson, JObject.FromObject), which writes a missing part such as "MouseButtons" as
    // JSON null. That is a JValue, not a C# null, so `?.` did not stop and indexing it threw "Cannot access child
    // value on Newtonsoft.Json.Linq.JValue" - logged every 30 s, and the tablet's page crashed the app. Only ever
    // index a part when it really is an object, and read numbers as nullable so a JSON null gives "unknown".
    private static JObject? Obj(JToken? t) => t as JObject;
    private static JObject? Props(JToken? t) => t is JObject o ? Obj(o["Properties"]) ?? o : null;

    private static JObject? FirstWheel(JObject? specs) => Obj((specs?["Wheels"] as JArray)?.FirstOrDefault());

    internal static TabletAboutInfo Parse(JToken t)
    {
        var props = Props(t) ?? new JObject();
        var specs = Obj(props["Specifications"]);
        var digi = Obj(specs?["Digitizer"]);
        var pen = Obj(specs?["Pen"]);

        float w = digi?["Width"]?.Value<float?>() ?? 0;
        float h = digi?["Height"]?.Value<float?>() ?? 0;
        float maxX = digi?["MaxX"]?.Value<float?>() ?? 0;

        // The active DeviceIdentifier carries the live VID/PID; fall back to the config's digitizer id.
        var id = Obj((Obj(t)?["Identifiers"] as JArray)?.FirstOrDefault())
                 ?? Obj((props["DigitizerIdentifiers"] as JArray)?.FirstOrDefault());

        uint? pressure = pen?["MaxPressure"]?.Value<uint?>();

        return new TabletAboutInfo
        {
            Name = props["Name"]?.ToString() ?? "",
            WidthMm = w,
            HeightMm = h,
            LpMm = w > 0 && maxX > 0 ? (int)Math.Round(maxX / w) : null,
            Lpi = w > 0 && maxX > 0 ? (int)Math.Round(maxX * 25.4 / w) : null,
            MaxPressure = pressure is > 0 ? pressure : null,
            PenButtons = pen?["ButtonCount"]?.Value<uint?>(),
            ExpressKeys = Obj(specs?["AuxiliaryButtons"])?["ButtonCount"]?.Value<uint?>(),
            MouseButtons = Obj(specs?["MouseButtons"])?["ButtonCount"]?.Value<uint?>(),
            WheelCount = (specs?["Wheels"] as JArray)?.Count ?? 0,
            StripCount = (specs?["Strips"] as JArray)?.Count ?? 0,
            // Attributes is null (JSON null) for most tablets: only index it when it is an object.
            WheelsAreTouchStrips = props["Attributes"] is JObject attrs
                && string.Equals(attrs["WheelsAreTouchStrips"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase),
            WheelsAreDials = FirstWheel(specs)?["RelativeWheelSteps"]?.Value<int?>() is > 0,
            DialClicksPerTurn = FirstWheel(specs)?["RelativeWheelSteps"]?.Value<int?>() is > 0 and var clicks ? clicks : null,
            WheelStepCount = FirstWheel(specs)?["AbsoluteWheelMax"]?.Value<int?>() is >= 0 and var max ? max + 1
                : FirstWheel(specs)?["RelativeWheelSteps"]?.Value<int?>() is > 0 and var rel ? rel : null,
            HasTouch = specs?["Touch"] is { Type: not JTokenType.Null },
            VendorId = id?["VendorID"]?.Value<int?>(),
            ProductId = id?["ProductID"]?.Value<int?>(),
        };
    }
}
