using Newtonsoft.Json.Linq;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>Mark Wilczenski, PTH-651: the four Touch Ring lights follow the ring mode.</summary>
public class IntuosProRingLedTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 0)]
    public void Report_IsTheLinuxProLayout(int led, byte second) =>
        Assert.Equal(new byte[] { 0x20, second, 0, 0, 0, 0, 0, 0, 0 }, IntuosProRingLeds.BuildReport(led));

    [Theory]
    [InlineData(0x056A, 0x315, true)]   // PTH-651
    [InlineData(0x056A, 0x314, true)]   // PTH-451
    [InlineData(0x056A, 0x317, true)]   // PTH-851
    [InlineData(0x056A, 132, false)]    // wireless receiver: a different note
    [InlineData(0x056A, 0xB8, false)]   // Intuos4
    public void Pro2013Only(int vid, int pid, bool expected) =>
        Assert.Equal(expected, IntuosProRingLeds.IsIntuosPro(vid, pid));

    [Fact]
    public void ModeFile_SecondMode_IsTheSecondLight()
    {
        Assert.True(IntuosProRingLeds.TryLed("2 4\nZoom\n", out var led));
        Assert.Equal(1, led);
    }

    [Fact]
    public void AnotherWheel_DoesNotMoveTheRingLights() =>
        Assert.False(IntuosProRingLeds.TryLed("2 4\nZoom\nwheel 1\n", out _));

    [Fact]
    public void PicksTheProInterface_AndSkipsTheWirelessReceiver()
    {
        var devices = JArray.Parse("""
        [
          {"VendorID":1386,"ProductID":789,"FeatureReportLength":0,"DeviceAttributes":{"USB_INTERFACE_NUMBER":"0"}},
          {"VendorID":1386,"ProductID":789,"FeatureReportLength":33,"DeviceAttributes":{"USB_INTERFACE_NUMBER":"2"}},
          {"VendorID":1386,"ProductID":132,"FeatureReportLength":33,"DeviceAttributes":{"USB_INTERFACE_NUMBER":"0"}}
        ]
        """);
        var t = Assert.Single(IntuosProRingLeds.PickInterfaces(devices));
        Assert.Equal((1386, 789, "2", 1), t);
    }
}
