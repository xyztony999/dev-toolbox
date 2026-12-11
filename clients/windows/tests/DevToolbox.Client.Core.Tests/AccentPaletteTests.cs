using DevToolbox.Client.Core.Theme;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>theme.ts 等价迁移的归一化/派生色测试（D4 §14）。</summary>
public sealed class AccentPaletteTests
{
    [Theory]
    [InlineData("#a34b2a", true)]
    [InlineData("#abc", true)]
    [InlineData(" #ABC ", true)]
    [InlineData("#abcd", false)]
    [InlineData("#12345", false)]
    [InlineData("a34b2a", false)]
    [InlineData("", false)]
    public void ValidAccent_FollowsSharedRule(string input, bool expected)
    {
        Assert.Equal(expected, AccentPalette.ValidAccent(input));
    }

    [Fact]
    public void NormalizeAccent_ExpandsShortHexAndLowercases()
    {
        Assert.Equal("#aabbcc", AccentPalette.NormalizeAccent("#abc"));
        Assert.Equal("#a34b2a", AccentPalette.NormalizeAccent(" #A34B2A "));
        Assert.Equal("#aabbcc", AccentPalette.NormalizeAccent("#aBc"));
    }

    [Fact]
    public void NormalizeAccent_InvalidReturnsEmpty()
    {
        Assert.Equal(string.Empty, AccentPalette.NormalizeAccent("#12345"));
        Assert.Equal(string.Empty, AccentPalette.NormalizeAccent("nope"));
    }

    [Fact]
    public void DefaultAccent_MatchesLegacyTheme()
    {
        Assert.Equal("#a34b2a", AccentPalette.DefaultAccent);
    }

    [Fact]
    public void Shade_LightensForDarkBaseAndDarkensForLightBase()
    {
        var lightened = AccentPalette.Shade("#000000", 0.18);
        Assert.Equal("#2e2e2e", lightened); // 0 + 255*0.18 ≈ 45.9 → 46 = 0x2e

        var darkened = AccentPalette.Shade("#a34b2a", -0.28);
        Assert.Equal("#75361e", darkened); // 163*0.72≈117.36→117=0x75; 75*0.72=54=0x36; 42*0.72≈30.24→30=0x1e
    }

    [Fact]
    public void Mix_BlendsChannelsByRatio()
    {
        // accent #a34b2a 与底色 #f7f4ee 按 0.82 混合（--accent-soft）
        // R:163+(247-163)*0.82=231.88→232=0xE8 G:75+(244-75)*0.82=213.58→214=0xD6 B:42+(238-42)*0.82=202.72→203=0xCB
        var soft = AccentPalette.Mix("#a34b2a", "#f7f4ee", 0.82);
        Assert.Equal("#e8d6cb", soft);
    }

    [Theory]
    [InlineData(ThemePref.Dark, false, true)]
    [InlineData(ThemePref.Dark, true, true)]
    [InlineData(ThemePref.System, true, true)]
    [InlineData(ThemePref.System, false, false)]
    [InlineData(ThemePref.Custom, true, true)]
    [InlineData(ThemePref.Custom, false, false)]
    [InlineData(ThemePref.Light, true, false)]
    public void ResolveDark_MatchesLegacyTheme(ThemePref pref, bool systemDark, bool expected)
    {
        Assert.Equal(expected, AccentPalette.ResolveDark(pref, systemDark));
    }

    [Theory]
    [InlineData("system", ThemePref.System)]
    [InlineData("dark", ThemePref.Dark)]
    [InlineData("custom", ThemePref.Custom)]
    [InlineData("light", ThemePref.Light)]
    [InlineData("", ThemePref.System)]
    [InlineData("bogus", ThemePref.System)]
    public void ThemePrefWireRoundTrip(string wire, ThemePref pref)
    {
        Assert.Equal(pref, ThemePrefExtensions.FromWire(wire));
        Assert.Equal(wire is "" or "bogus" ? "system" : wire, pref.ToWire());
    }
}
