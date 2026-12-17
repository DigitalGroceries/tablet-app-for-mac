using OpenTabletDriver.Desktop.Interop.Input.Keyboard;
using Xunit;

namespace OpenTabletDriver.Tests
{
    /// <summary>Tablet App for Mac #347 (Digital Groceries' build 1 test, 16 Dec 2026: "The Mute check box was never affected"):
    /// the sound and media keys go to macOS as system-defined keys, the way a Mac keyboard sends them.</summary>
    public class MacOSMediaKeysTests
    {
        [Theory]
        [InlineData("VolumeUp", 0)]
        [InlineData("VolumeDown", 1)]
        [InlineData("BrightnessUp", 2)]
        [InlineData("BrightnessDown", 3)]
        [InlineData("Mute", 7)]
        [InlineData("PlayPause", 16)]
        [InlineData("NextSong", 17)]
        [InlineData("PreviousSong", 18)]
        [InlineData("StopSong", 16)]   // Digital Groceries 17 Dec: "Stop = Pause" (the Mac's Play/Pause key)
        public void Each_media_key_has_the_Macs_own_number(string key, int nxKeyType) =>
            Assert.Equal(nxKeyType, MacOSSystemKeys.Keys[key]);

        [Fact]
        public void Only_the_brightness_keys_get_the_screen_logic()
        {
            Assert.True(MacOSSystemKeys.IsBrightness(MacOSSystemKeys.Keys["BrightnessUp"]));
            Assert.True(MacOSSystemKeys.IsBrightness(MacOSSystemKeys.Keys["BrightnessDown"]));
            Assert.False(MacOSSystemKeys.IsBrightness(MacOSSystemKeys.Keys["Mute"]));
            Assert.False(MacOSSystemKeys.IsBrightness(MacOSSystemKeys.Keys["VolumeUp"]));
        }

        [Fact]
        public void Mute_is_sent_as_key_7_down_then_up()
        {
            // data1 = key << 16 | (0xA down / 0xB up) << 8, as in IOKit's NX system-defined events
            Assert.Equal((7L << 16) | (0xAL << 8), MacOSSystemKeys.Data1(7, true));
            Assert.Equal((7L << 16) | (0xBL << 8), MacOSSystemKeys.Data1(7, false));
        }
    }
}
