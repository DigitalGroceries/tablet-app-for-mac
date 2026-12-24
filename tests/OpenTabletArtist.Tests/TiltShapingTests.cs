using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenTabletArtist.Domain;
using OpenTabletArtist.Dynamics;
using OpenTabletArtist.Services;
using OpenTabletDriver.Desktop;
using OpenTabletDriver.Desktop.Profiles;
using OpenTabletDriver.Desktop.Reflection;
using OpenTabletDriver.Plugin.Tablet;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 24 step 2 (Digital Groceries 21 Dec 2026, the owner's edited Tilt &amp; rotation picture): barrel rotation reaches Mac apps, and
/// the Tilt sensitivity, Tilt offset ("Use how I hold the pen") and Rotation offset sliders shape what apps receive. A virtual Art Pen drives the
/// real Pen Dynamics filter.</summary>
public class TiltShapingTests
{
    private sealed class ArtPenReport : ITabletReport, ITiltReport, IRotationReport
    {
        public byte[] Raw { get; set; } = Array.Empty<byte>();
        public Vector2 Position { get; set; }
        public uint Pressure { get; set; }
        public bool[] PenButtons { get; set; } = new bool[2];
        public Vector2 Tilt { get; set; }
        public int Rotation { get; set; }
    }

    private static DynamicsFilter Filter(string tablet = "Wacom PTK-440") => new()
    {
        Tablet = new TabletReference(OfflineTablet.ConfigFor(tablet)!, Array.Empty<DeviceIdentifier>()),
        Maximum = 1f, InputMaximum = 1f, TiltSensitivity = 1f,
    };

    private static ArtPenReport Run(DynamicsFilter f, Vector2 tilt, int rotation)
    {
        ArtPenReport? got = null;
        f.Emit += r => got = (ArtPenReport)r;
        f.Consume(new ArtPenReport { Pressure = 500, Tilt = tilt, Rotation = rotation });
        return got!;
    }

    [Fact]
    public void Default_sliders_leave_the_pen_untouched()
    {
        var r = Run(Filter(), new Vector2(20, -30), 123);
        Assert.Equal(new Vector2(20, -30), r.Tilt);
        Assert.Equal(123, r.Rotation);
    }

    [Fact]
    public void Sensitivity_scales_tilt_and_keeps_it_within_90_degrees()
    {
        var f = Filter(); f.TiltSensitivity = 2f;
        Assert.Equal(new Vector2(40, -60), Run(f, new Vector2(20, -30), 0).Tilt);
        var g = Filter(); g.TiltSensitivity = 2f;
        Assert.Equal(new Vector2(90, -90), Run(g, new Vector2(60, -60), 0).Tilt);
        var h = Filter(); h.TiltSensitivity = 0.5f;
        Assert.Equal(new Vector2(10, -15), Run(h, new Vector2(20, -30), 0).Tilt);
    }

    [Fact]
    public void Use_how_I_hold_the_pen_makes_that_hold_upright()
    {
        var shape = TiltShape.Default.WithHold(new Vector2(12, 25));
        Assert.Equal(new Vector2(0, 0), shape.Apply(new Vector2(12, 25)));
        var f = Filter(); f.TiltOffsetX = (float)shape.OffsetX; f.TiltOffsetY = (float)shape.OffsetY;
        Assert.Equal(new Vector2(0, 0), Run(f, new Vector2(12, 25), 0).Tilt);
        Assert.Equal(new Vector2(-12, -25), Run(Filter2(f), new Vector2(0, 0), 0).Tilt);
        static DynamicsFilter Filter2(DynamicsFilter like) { var g = Filter(); g.TiltOffsetX = like.TiltOffsetX; g.TiltOffsetY = like.TiltOffsetY; return g; }
    }

    [Fact]
    public void The_offset_slider_keeps_the_held_direction()
    {
        var shape = TiltShape.Default.WithHold(new Vector2(30, 40));   // 50° toward (0.6, 0.8)
        Assert.Equal(50, shape.OffsetAmount, 3);
        var half = shape.WithOffsetAmount(25);
        Assert.Equal(15, half.OffsetX, 3); Assert.Equal(20, half.OffsetY, 3);
        Assert.Equal(25, TiltShape.Default.WithOffsetAmount(25).OffsetY, 3);   // no hold yet: toward you
        Assert.Equal(TiltShape.MaxOffset, TiltShape.Default.WithHold(new Vector2(80, 0)).OffsetAmount, 3);
    }

    [Fact]
    public void Rotation_offset_turns_the_barrel_inside_the_pens_range()
    {
        // PTK-440 (Intuos4): -900..899, a full turn
        var f = Filter(); f.RotationOffset = 90f;
        Assert.Equal(-900 + 450, Run(f, Vector2.Zero, -900).Rotation);
        var g = Filter(); g.RotationOffset = 90f;
        Assert.Equal(-450, Run(g, Vector2.Zero, 899).Rotation);   // wraps round past the end (range 1799 steps: 899 + 449.75 wraps to -450)
        var h = Filter(); h.RotationOffset = -180f;
        Assert.Equal(-900, Run(h, Vector2.Zero, 0).Rotation);
        Assert.Equal(90, TiltShape.Default with { RotationOffset = 120 } is var s ? s.ApplyRotationDegrees(330) : 0);
    }

    [Fact]
    public void The_sliders_are_saved_and_survive_a_pressure_curve_save()
    {
        var profile = new Profile { Tablet = "Wacom PTK-440", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)), Filters = new PluginSettingStoreCollection() };
        var settings = new Settings { Profiles = new ProfileCollection { profile } };
        var shape = new TiltShape(1.5, 10, -5, 45);
        PressureCurveProfile.WriteTiltShape(settings, "Wacom PTK-440", shape);
        Assert.Equal(shape, PressureCurveProfile.ReadTiltShape(profile));
        PressureCurveProfile.Write(settings, "Wacom PTK-440", PenDynamicsSettings.Default, enable: true);
        Assert.Equal(shape, PressureCurveProfile.ReadTiltShape(profile));
        Assert.Single(profile.Filters, f => f.Path == PressureCurveProfile.FilterTypeName);
        Assert.Equal(TiltShape.Default, PressureCurveProfile.ReadTiltShape(new Profile { Tablet = "Other", OutputMode = new PluginSettingStore(typeof(OpenTabletDriver.Desktop.Output.AbsoluteMode)), Filters = new PluginSettingStoreCollection() }));
    }

    // ---- a virtual Art Pen on an Intuos4 (PTK-440): the rotation packet, checked against Linux's wacom_wac.c (packet type 5,
    //      t = data[6] << 3 | data[7] >> 5 & 7, twist = bit 5 of data[7] ? (t - 1) / 2 : -t / 2) ----

    [Theory]
    [InlineData(0x70, 0xA0, 450)]    // bit 5 set: turned one way
    [InlineData(0x70, 0x80, -450)]   // bit 5 clear: the other way
    [InlineData(0x00, 0x20, 0)]
    public void The_Intuos4_reader_passes_on_Art_Pen_rotation(byte d6, byte d7, int expected)
    {
        var packet = new byte[10];
        packet[0] = 0x02; packet[1] = 0xEA;   // pen in range, packet type 5 = rotation
        packet[6] = d6; packet[7] = d7;
        var r = new OpenTabletDriver.Configurations.Parsers.Wacom.Intuos4.Intuos4ReportParser().Parse(packet);
        var rot = Assert.IsAssignableFrom<IRotationReport>(r);
        Assert.Equal(expected, rot.Rotation);
        int t = d6 << 3 | (d7 >> 5) & 7;
        int linux = (d7 & 0x20) != 0 ? (t - 1) / 2 : -(t / 2);
        Assert.InRange(rot.Rotation - linux, -1, 1);
        var cfg = OfflineTablet.ConfigFor("Wacom PTK-440")!.Specifications.Pen;
        Assert.Equal(-900, cfg.MinRotation); Assert.Equal(899u, cfg.MaxRotation);
    }

    // ---- step 3: the diagnostic file says whether the pen sends tilt and rotation ----

    [Fact]
    public void The_diagnostic_file_shows_the_pens_tilt_and_rotation()
    {
        PenOrientationLog.Reset();
        Assert.Contains("No pen reports since the app started", PenOrientationLog.Text());
        PenOrientationLog.Record(true, 173, 53, null);
        PenOrientationLog.Record(true, 170, 60, 302);
        PenOrientationLog.Record(true, 171, 58, 40);
        var dir = Directory.CreateTempSubdirectory().FullName;
        var zip = DiagnosticBundle.Create(dir, new[] { "Intuos" }, Array.Empty<string>(), "1.0",
            permissions: () => "", eventTaps: () => "", inputDevices: () => "", tabletInterfaces: () => "", macAndScreens: () => "", usbDevices: () => "");
        using var z = System.IO.Compression.ZipFile.OpenRead(zip);
        using var r = new StreamReader(z.GetEntry("summary.txt")!.Open());
        var text = r.ReadToEnd();
        Assert.Contains("Pen tilt and rotation:", text);
        Assert.Contains("Last report: direction 171°, tilt 58° (90° = upright), rotation 40°", text);
        Assert.Contains("(3 reports): tilt seen, barrel rotation seen (40° to 302°)", text);
        PenOrientationLog.Reset();
        PenOrientationLog.Record(false, 0, 0, null);
        Assert.Contains("Last report: no tilt, rotation —", PenOrientationLog.Text());
        Assert.Contains("tilt never seen, barrel rotation never seen", PenOrientationLog.Text());
        PenOrientationLog.Reset();
    }

    // ---- the Mac output: before step 2 only Linux sent rotation ----

    private static string Source(string relative, [CallerFilePath] string thisFile = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", relative));

    [Fact]
    public void The_Mac_mouse_sends_barrel_rotation_to_apps()
    {
        var mouse = Source("external/OpenTabletDriver/OpenTabletDriver.Desktop/Interop/Input/MacOSVirtualMouse.cs");
        Assert.Matches(@"class MacOSVirtualMouse : [^\n]*IRotationHandler", mouse);
        Assert.Contains("WacomCapabilityMask.rotationBitMask", mouse);
        Assert.Contains("CGEventField.tabletEventRotation, _rotationDegrees.Value", mouse);
        Assert.Contains("tabletEventRotation = 22", Source("external/OpenTabletDriver/OpenTabletDriver.Native/OSX/Input/CGEventField.cs"));
        Assert.Contains("rotationBitMask = 0x2000", Source("external/OpenTabletDriver/OpenTabletDriver.Native/OSX/Input/WacomCapabilityMask.cs"));
    }

    [Fact]
    public void Rotation_percentage_becomes_degrees()
    {
        // no real mouse event is made: only the stored value is read
        var m = (OpenTabletDriver.Desktop.Interop.Input.Absolute.MacOSAbsolutePointer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(
            typeof(OpenTabletDriver.Desktop.Interop.Input.Absolute.MacOSAbsolutePointer));
        var f = typeof(OpenTabletDriver.Desktop.Interop.Input.MacOSVirtualMouse).GetField("_rotationDegrees",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        // V36 item 67: the pen's zero is the MIDDLE of its range (this test held the half-turn fault: it expected 0.25 to be 90)
        m.SetRotation(0.5f); Assert.Equal(0f, (float?)f.GetValue(m));
        m.SetRotation(0.75f); Assert.Equal(90f, (float?)f.GetValue(m));
        m.SetRotation(0f); Assert.Equal(180f, (float?)f.GetValue(m));
        m.SetRotation(0.25f); Assert.Equal(270f, (float?)f.GetValue(m));
    }
}
