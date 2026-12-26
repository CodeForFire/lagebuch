using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LageBuch.App.Tests;

// The look comes from CodeForFire/brand (brand.json) through the tokens in Theme/. A value typed into
// a view stays behind when the brand changes and cannot follow the light theme, so none may (#680).
public class ThemeTokenTests
{
    // The map and its legend are drawn on the map's own paper, and the fire game is its own little
    // world: neither follows the app's theme.
    private static readonly HashSet<string> ColourExceptions = new(StringComparer.Ordinal)
    {
        "LagekarteView.axaml",
        "FireGameView.axaml",
    };

    [Fact]
    public void No_view_sets_a_fixed_colour()
    {
        var fixedColour = new Regex("\"[^\"]*#[0-9A-Fa-f]{6,8}[^\"]*\"|=\"(White|Black)\"", RegexOptions.None, TimeSpan.FromSeconds(5));

        Assert.DoesNotContain(Lines(ColourExceptions), l => fixedColour.IsMatch(l));
    }

    // StaticResource keeps the colour a view was built with when DARSTELLUNG changes.
    [Fact]
    public void Colours_are_taken_so_that_they_follow_the_theme()
    {
        var frozen = new Regex(@"\{StaticResource (\w+(Brush|Color)|\w+Glow(Off)?)\}", RegexOptions.None, TimeSpan.FromSeconds(5));

        Assert.DoesNotContain(Lines([]), l => frozen.IsMatch(l));
    }

    // The type ramp is the brand's. DynamicResource, because the font scale changes it at runtime.
    [Fact]
    public void No_view_sets_a_fixed_font_size()
    {
        var literal = new Regex("FontSize=\"[\\d.]+\"|FontSize\" Value=\"[\\d.]+\"|StaticResource FontSize", RegexOptions.None, TimeSpan.FromSeconds(5));

        Assert.DoesNotContain(Lines([]), l => literal.IsMatch(l));
    }

    // Inside a template an inline DynamicResource ranks below every style that has a class, so
    // Classes="mono" would silently paint over it. Such a text takes
    // its colour and its size from a class.
    [Fact]
    public void A_text_with_a_class_inside_a_template_has_no_inline_colour_or_size()
    {
        var overridden = Files([]).SelectMany(f => XDocument.Load(f, LoadOptions.SetLineInfo)
            .Descendants()
            .Where(e => e.Ancestors().Any(a => a.Name.LocalName is "DataTemplate" or "ControlTemplate"))
            .Where(e => (e.Name.LocalName is "TextBlock" or "SelectableTextBlock") && e.Attribute("Classes") is not null)
            .Where(e => e.Attributes().Any(a => a.Name.LocalName is "Foreground" or "FontSize"
                && a.Value.StartsWith("{DynamicResource", StringComparison.Ordinal)))
            .Select(e => $"{Path.GetFileName(f)}:{((System.Xml.IXmlLineInfo)e).LineNumber}"));

        Assert.Empty(overridden);
    }

    // The same trap one level up: "Button.icon-btn PathIcon" paints over the icon's own colour. The
    // amber "was edited" icon of an ETB row went grey that way.
    [Fact]
    public void An_icon_that_a_style_colours_by_its_parent_has_no_inline_colour_in_a_template()
    {
        var styled = Files([])
            .SelectMany(f => XDocument.Load(f).Descendants().Where(e => e.Name.LocalName == "Style"))
            .Where(s => s.Elements().Any(e => (string?)e.Attribute("Property") == "Foreground"))
            .SelectMany(s => ((string?)s.Attribute("Selector") ?? string.Empty).Split(','))
            .Select(s => Regex.Match(s, @"^\s*\w+\.([\w-]+)\s*>?\s*PathIcon\s*$", RegexOptions.None, TimeSpan.FromSeconds(5)))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("icon-btn", styled);

        var overridden = Files([]).SelectMany(f => XDocument.Load(f, LoadOptions.SetLineInfo)
            .Descendants()
            .Where(e => e.Name.LocalName == "PathIcon")
            .Where(e => ((string?)e.Attribute("Foreground"))?.StartsWith("{DynamicResource", StringComparison.Ordinal) == true)
            .Where(e => e.Ancestors().Any(a => a.Name.LocalName is "DataTemplate" or "ControlTemplate"))
            .Where(e => e.Ancestors().Any(a => ((string?)a.Attribute("Classes") ?? string.Empty).Split(' ').Any(styled.Contains)))
            .Select(e => $"{Path.GetFileName(f)}:{((System.Xml.IXmlLineInfo)e).LineNumber}"));

        Assert.Empty(overridden);
    }

    private static IEnumerable<string> Lines(HashSet<string> exceptions) =>
        Files(exceptions).SelectMany(f => File.ReadLines(f).Select((line, i) => $"{Path.GetFileName(f)}:{i + 1}: {line.Trim()}"));

    private static IEnumerable<string> Files(HashSet<string> exceptions)
    {
        var app = Path.Join(RepoRoot(), "src", "LageBuch.App.Shared");
        return Directory.GetFiles(Path.Join(app, "Views"), "*.axaml", SearchOption.AllDirectories)
            .Append(Path.Join(app, "Theme", "Styles.axaml"))
            .Where(f => !exceptions.Contains(Path.GetFileName(f)));
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "LageBuch.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("LageBuch.sln not found above " + AppContext.BaseDirectory);
    }
}
