using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using OpenTabletArtist.Services;
using Xunit;

namespace OpenTabletArtist.Tests;

/// <summary>V33 #283: a settings file made on 2 December 2026 showed "12 Feb 2026" on an Irish Mac. The made-on date
/// must be the same whatever date order the Mac uses.</summary>
public class SettingsDateCultureTests
{
    [Theory]
    [InlineData("en-IE")]
    [InlineData("en-GB")]
    [InlineData("en-US")]
    [InlineData("bg-BG")]
    [InlineData("de-DE")]
    public void MadeOnDate_IsTheSame_InEveryDateOrder(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            foreach (var text in new[] { "2026-12-02T18:51:44.6272640Z", "2026-12-02T18:52:48.502464Z" })
            {
                var d = SettingsBundle.CreatedOf(JObject.Parse($"{{\"format\":1,\"created\":\"{text}\"}}")).ToUniversalTime();
                Assert.Equal(new DateTime(2026, 12, 2), d.Date);
                Assert.Equal(18, d.Hour);
            }
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void NoDate_GivesTheEmptyDate() =>
        Assert.Equal(default, SettingsBundle.CreatedOf(JObject.Parse("{\"format\":1}")));
}
