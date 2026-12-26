using System.Globalization;
using System.Xml.Linq;

namespace LageBuch.App.Tests;

// Dark.axaml and Light.axaml are the same theme twice. A key only one of them has is a colour that
// vanishes in the other.
public class ThemeResourceTests
{
    private static readonly XName Key = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

    [Fact]
    public void Both_themes_hold_the_same_keys()
    {
        Assert.Equal(Own("Dark").Keys.Order(StringComparer.Ordinal), Own("Light").Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Brand("Dark").Keys.Order(StringComparer.Ordinal), Brand("Light").Keys.Order(StringComparer.Ordinal));
    }

    // The brand checks its own colours; these are the ones only Lagebuch has.
    [Theory]
    [InlineData("AmberTextColor", "AmberWashColor", 4.5)]
    [InlineData("AmberTextColor", "SurfaceColor", 4.5)]
    [InlineData("AmberTextColor", "AppBgColor", 4.5)]
    [InlineData("LinkInkColor", "LinkWashColor", 4.5)]
    [InlineData("TextPrimaryColor", "PanelColor", 4.5)]
    [InlineData("TextSecondaryColor", "PanelColor", 4.5)]
    [InlineData("TextMutedColor", "PanelColor", 4.5)]
    [InlineData("TextPrimaryColor", "RowSelectedColor", 4.5)]
    [InlineData("TextPrimaryColor", "RowHoverColor", 4.5)]
    [InlineData("TextPrimaryColor", "NavSelectedColor", 4.5)]
    [InlineData("TextPrimaryColor", "AlarmRowSelectedColor", 4.5)]
    [InlineData("AmberTextColor", "AlarmRowSelectedColor", 4.5)]
    [InlineData("OnErrorColor", "ErrorColor", 4.5)]
    [InlineData("OnSignalColor", "SignalDeepColor", 4.5)]
    [InlineData("OnDwellingColor", "DwellingSearchedColor", 1.5)] // The paper form's green, unchanged in dark.
    [InlineData("OnDwellingColor", "DwellingAffectedColor", 3.4)] // Likewise its red.
    [InlineData("AlarmTextColor", "SignalWashColor", 4.5)]
    [InlineData("AlarmTextColor", "AlarmRowHoverColor", 4.5)]
    [InlineData("AlarmTextColor", "AlarmRowSelectedColor", 4.2)] // Dark; the light one is above 5.
    [InlineData("LinkColor", "SurfaceColor", 3)]
    [InlineData("BorderStrongColor", "PanelColor", 3)]
    [InlineData("DwellingOpenColor", "SurfaceColor", 3)]
    [InlineData("DwellingSearchedColor", "SurfaceColor", 3)]
    [InlineData("DwellingAffectedColor", "SurfaceColor", 3)]
    public void Own_colours_stand_out_in_both_themes(string ink, string ground, double minimum)
    {
        foreach (var theme in new[] { "Dark", "Light" })
        {
            var colours = Brand(theme).Concat(Own(theme)).ToDictionary(StringComparer.Ordinal);
            var contrast = Contrast(colours[ink], colours[ground]);
            Assert.True(contrast >= minimum, $"{theme}: {ink} on {ground} is {contrast.ToString("0.00", CultureInfo.InvariantCulture)}:1");
        }
    }

    // The light theme is for daylight, so what the dark one inherited from the paper form does not do.
    [Theory]
    [InlineData("OnDwellingColor", "DwellingSearchedColor")]
    [InlineData("OnDwellingColor", "DwellingAffectedColor")]
    [InlineData("AlarmTextColor", "AlarmRowSelectedColor")]
    public void The_light_theme_reads_in_daylight(string ink, string ground)
    {
        var colours = Brand("Light").Concat(Own("Light")).ToDictionary(StringComparer.Ordinal);

        Assert.True(Contrast(colours[ink], colours[ground]) >= 4.5, $"{ink} on {ground}");
    }

    private static Dictionary<string, string> Own(string theme) => Resources($"{theme}.axaml");

    private static Dictionary<string, string> Brand(string theme) => Resources(Path.Join("Brand", $"Palette.{theme}.axaml"));

    private static Dictionary<string, string> Resources(string file) =>
        XDocument.Load(Path.Join(ThemeTokenTests.RepoRoot(), "src", "LageBuch.App.Shared", "Theme", file)).Root!.Elements()
            .Where(e => e.Attribute(Key) is not null)
            .ToDictionary(e => e.Attribute(Key)!.Value, e => e.Value, StringComparer.Ordinal);

    private static double Contrast(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    // Opaque colours only (#RRGGBB).
    private static double Luminance(string hex)
    {
        Assert.Equal(7, hex.Length);
        double Channel(int at)
        {
            var c = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }
}
