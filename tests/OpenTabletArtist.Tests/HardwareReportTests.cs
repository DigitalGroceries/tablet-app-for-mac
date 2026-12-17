using System;
using System.IO;
using System.IO.Compression;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>TASKS #336: the report's "Mac and screens" and "USB devices" sections. The samples are shaped like real
/// system_profiler output and carry serial numbers and machine IDs on purpose: none of them may reach the report.</summary>
public class HardwareReportTests(Xunit.ITestOutputHelper output)
{
    const string Profiler = """
    {
      "SPDisplaysDataType": [{
        "_name": "Apple M1 Pro", "sppci_model": "Apple M1 Pro", "sppci_cores": "16",
        "spdisplays_ndrvs": [
          { "_name": "Color LCD", "_spdisplays_display-product-id": "a050", "_spdisplays_display-serial-number": "fd626d62",
            "_spdisplays_display-vendor-id": "610", "_spdisplays_displayID": "1", "_spdisplays_pixels": "3456 x 2234",
            "_spdisplays_resolution": "1728 x 1117 @ 120.00Hz", "spdisplays_connection_type": "spdisplays_internal",
            "spdisplays_display_type": "spdisplays_built-in-liquid-retina-xdr", "spdisplays_main": "spdisplays_yes",
            "spdisplays_mirror": "spdisplays_off", "spdisplays_online": "spdisplays_yes" },
          { "_name": "SONY TV", "_spdisplays_display-serial-number": "SNY0099887766", "_spdisplays_display-vendor-id": "4d9",
            "_spdisplays_display-year": "2019", "_spdisplays_pixels": "3840 x 2160", "_spdisplays_resolution": "3840 x 2160 @ 60.00Hz",
            "spdisplays_mirror": "spdisplays_off", "spdisplays_online": "spdisplays_yes" }
        ]
      }],
      "SPHardwareDataType": [{
        "_name": "hardware_overview", "chip_type": "Apple M1 Pro", "machine_model": "MacBookPro18,3",
        "machine_name": "MacBook Pro", "number_processors": "proc 10:8:2", "physical_memory": "16 GB",
        "platform_UUID": "1A2B3C4D-1111-2222-3333-444455556666", "provisioning_UDID": "00006000-001A2B3C4D5E6F70",
        "serial_number": "C02XYZ123ABC", "model_number": "MK193B/A"
      }]
    }
    """;

    static readonly ScreenInfo[] Screens =
    {
        new(1, 0, 0, 1728, 1117, 3456, 2234, 345, 223, true, true, 0, 1552, 41040),
        new(2, 1728, -400, 3840, 2160, 3840, 2160, 1210, 680, false, false, 0, 1241, 0),
    };

    const string Lid = """
    +-o AppleSmartBatteryManager  <class IOService>
        "AppleClamshellState" = No
        "AppleClamshellCausesSleep" = Yes
    """;

    const string Usb = """
    {
      "SPUSBHostDataType": [{ "_name": "USB31Bus", "_items": [
        { "_name": "Intuos PTK-440", "USBDeviceKeyLocationID": "0x01100000", "USBDeviceKeyProductID": "0x00b8",
          "USBDeviceKeySerialNumber": "8BQ00X1234567", "USBDeviceKeyVendorID": "0x056a", "USBDeviceKeyVendorName": "Wacom Co.,Ltd.",
          "USBDeviceKeyLinkSpeed": "12 Mb/s" },
        { "_name": "Jamie’s Hub", "USBDeviceKeyVendorID": "0x2109", "_items": [
          { "_name": "USB Receiver", "USBDeviceKeyVendorName": "Logitech", "USBDeviceKeySerialNumber": "LOGI-SERIAL-999" } ] }
      ] }],
      "SPUSBDataType": [{ "_name": "USB30Bus", "_items": [
        { "_name": "PTH-660", "location_id": "0x14200000 / 3", "manufacturer": "Wacom Co.,Ltd.", "product_id": "0x0357",
          "serial_num": "1AB2345678", "vendor_id": "0x056a  (WACOM Co., Ltd.)", "device_speed": "full_speed" } ] }]
    }
    """;

    static readonly string[] Secrets =
    {
        "C02XYZ123ABC", "1A2B3C4D-1111", "00006000-001A2B3C4D5E6F70", "fd626d62", "SNY0099887766", "MK193B/A",
        "8BQ00X1234567", "LOGI-SERIAL-999", "1AB2345678", "0x01100000", "0x14200000", "Jamie",
    };

    [Fact]
    public void Mac_model_chip_cores_and_memory_are_listed()
    {
        var s = HardwareReport.FormatMacAndScreens(Profiler, Screens, Lid);
        Assert.Contains("Model: MacBook Pro", s);
        Assert.Contains("Model identifier: MacBookPro18,3", s);
        Assert.Contains("Chip: Apple M1 Pro", s);
        Assert.Contains("Cores: 10 (8 performance, 2 efficiency)", s);
        Assert.Contains("Memory: 16 GB", s);
        Assert.Contains("Lid: open", s);
    }

    [Fact]
    public void Every_screen_is_named_with_its_resolution()
    {
        var s = HardwareReport.FormatMacAndScreens(Profiler, Screens, Lid);
        Assert.Contains("- Color LCD", s);
        Assert.Contains("Resolution: 1728 x 1117 @ 120.00Hz", s);
        Assert.Contains("Type: built-in-liquid-retina-xdr", s);
        Assert.Contains("Connection: internal", s);
        Assert.Contains("- SONY TV", s);
        Assert.Contains("Pixels: 3840 x 2160", s);
        Assert.Contains("Year: 2019", s);
    }

    [Fact]
    public void Arrangement_gives_place_size_and_kind_of_every_screen()
    {
        var s = HardwareReport.FormatMacAndScreens(Profiler, Screens, Lid);
        Assert.Contains("Screen 1 (main, built-in): at 0,0, 1728 x 1117 points = 3456 x 2234 pixels", s);
        Assert.Contains("(16.2 in)", s);
        Assert.Contains("Screen 2 (external): at 1728,-400, 3840 x 2160 points", s);
        Assert.Contains("(54.6 in)", s);
        Assert.Contains("Whole desktop: 0,-400 to 5568,1760 (5568 x 2160 points)", s);
        // Listed top to bottom: the TV sits higher than the built-in screen.
        Assert.True(s.IndexOf("Screen 2 (", StringComparison.Ordinal) < s.IndexOf("Screen 1 (", StringComparison.Ordinal));
    }

    [Fact]
    public void No_serial_number_or_machine_id_reaches_the_report()
    {
        var all = HardwareReport.FormatMacAndScreens(Profiler, Screens, Lid) + HardwareReport.FormatUsb(Usb);
        foreach (var secret in Secrets) Assert.DoesNotContain(secret, all);
    }

    [Fact]
    public void Usb_devices_are_listed_with_maker_ids_and_speed_nested_under_hubs()
    {
        var s = HardwareReport.FormatUsb(Usb);
        Assert.Contains("- Intuos PTK-440 (maker Wacom Co.,Ltd., vendor 0x056a, product 0x00b8, speed 12 Mb/s)", s);
        Assert.Contains("    - Hub (vendor 0x2109)", s);
        Assert.Contains("      - USB Receiver (maker Logitech)", s);
        Assert.Contains("- PTH-660 (maker Wacom Co.,Ltd., vendor 0x056a  (WACOM Co., Ltd.), product 0x0357, speed full speed)", s);
    }

    [Theory]
    [InlineData("\"AppleClamshellState\" = Yes", "closed")]
    [InlineData("\"AppleClamshellState\" = No", "open")]
    [InlineData("", "unknown (no lid, or not read)")]
    public void Lid_state_is_read_from_ioreg(string ioreg, string expected) =>
        Assert.Equal(expected, HardwareReport.LidState(ioreg));

    [Fact]
    public void Missing_or_broken_output_never_throws()
    {
        Assert.Contains("(not read)", HardwareReport.FormatMacAndScreens(null, Array.Empty<ScreenInfo>(), null));
        Assert.Contains("(not read)", HardwareReport.FormatMacAndScreens("{ broken", Array.Empty<ScreenInfo>(), "x"));
        Assert.Equal("  (not read)", HardwareReport.FormatUsb("not json"));
        Assert.Equal("  (none found)", HardwareReport.FormatUsb("{}"));
    }

    [Fact]
    public void Summary_has_the_mac_and_screens_and_usb_sections()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var zip = DiagnosticBundle.Create(dir, new[] { "Intuos" }, Array.Empty<string>(), "1.0",
            macAndScreens: () => HardwareReport.FormatMacAndScreens(Profiler, Screens, Lid),
            usbDevices: () => HardwareReport.FormatUsb(Usb));
        using var z = ZipFile.OpenRead(zip);
        using var r = new StreamReader(z.GetEntry("summary.txt")!.Open());
        var s = r.ReadToEnd();
        Assert.Contains("Mac and screens:", s);
        Assert.Contains("Model: MacBook Pro", s);
        Assert.Contains("USB devices:", s);
        Assert.Contains("Intuos PTK-440", s);
        foreach (var secret in Secrets) Assert.DoesNotContain(secret, s);
    }

    [Fact]
    public void Live_collect_never_throws_on_this_machine()
    {
        var mac = HardwareReport.CollectMacAndScreens();
        var usb = HardwareReport.CollectUsb();
        output.WriteLine(mac); output.WriteLine("USB:"); output.WriteLine(usb);
        Assert.False(string.IsNullOrWhiteSpace(mac));
        Assert.False(string.IsNullOrWhiteSpace(usb));
        if (!OperatingSystem.IsMacOS()) return;
        // On a real Mac: the model is read, and this Mac's own serial number and hardware UUID are not in the text.
        Assert.Contains("Model identifier:", mac);
        Assert.Contains("Arrangement", mac);
        var ioreg = InputDeviceReport.RunTool("/usr/sbin/ioreg", new[] { "-rd1", "-c", "IOPlatformExpertDevice" }, 4000) ?? "";
        foreach (var key in new[] { "IOPlatformSerialNumber", "IOPlatformUUID" })
        {
            var m = System.Text.RegularExpressions.Regex.Match(ioreg, "\"" + key + "\"\\s*=\\s*\"([^\"]+)\"");
            if (m.Success && m.Groups[1].Value.Length >= 6)
                Assert.DoesNotContain(m.Groups[1].Value, mac + usb);
        }
    }

    /// <summary>V35 #348 (Digital Groceries' diagnostic of 16 Dec 21:01, M1 Pro on macOS 27.2.1): four numbers since macOS 26.3.1 (super cores).</summary>
    [Theory]
    [InlineData("proc 10:0:8:2", "10 (8 performance, 2 efficiency)")]   // Digital Groceries' M1 Pro, read on his Mac 17 Dec 12:57 UTC (System Information: "10 (8 Performance and 2 Efficiency)")
    [InlineData("proc 10:4:0:6", "10 (4 super, 6 efficiency)")]
    [InlineData("proc 18:6:12:0", "18 (6 super, 12 performance)")]
    [InlineData("proc 10:8:2", "10 (8 performance, 2 efficiency)")]     // older macOS
    public void Cores_read_three_and_four_numbers(string raw, string shown) => Assert.Equal(shown, HardwareReport.Cores(raw));

    [Fact]
    public void A_screen_without_a_name_is_not_called_spdisplays_display()
    {
        Assert.Equal("Screen with no name", HardwareReport.ScreenName("spdisplays_display"));
        Assert.Equal("Screen with no name", HardwareReport.ScreenName(null));
        Assert.Equal("Color LCD", HardwareReport.ScreenName("Color LCD"));
    }
}
