using OpenTabletDriver.Configurations.Parsers.Wacom.IntuosV3;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V36 item 30 (b) (Grok Bot's check of OpenTabletDriver 0.6.x, 21 Dec 2026): Wacom One, Intuos Pro 2025 and the other IntuosV3 tablets send
/// tilt as signed bytes; a virtual pen packet must read -1, -60 and +60 exactly, as upstream now does.</summary>
public class IntuosV3TiltTests
{
    [Theory]
    [InlineData(0x00, 0)]
    [InlineData(0x3C, 60)]
    [InlineData(0xFF, -1)]
    [InlineData(0xC4, -60)]
    [InlineData(0x80, -128)]
    public void Tilt_is_a_signed_byte(byte raw, int expected)
    {
        var packet = new byte[16];
        packet[0] = 0x10; packet[1] = 0x20;
        packet[9] = raw; packet[11] = raw;
        var r = new IntuosV3Report(packet);
        Assert.Equal(expected, (int)r.Tilt.X);
        Assert.Equal(expected, (int)r.Tilt.Y);
    }
}
