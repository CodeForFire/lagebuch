using System.Text.RegularExpressions;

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

    private static IEnumerable<string> Lines(HashSet<string> exceptions)
    {
        var app = Path.Join(RepoRoot(), "src", "LageBuch.App.Shared");
        var files = Directory.GetFiles(Path.Join(app, "Views"), "*.axaml", SearchOption.AllDirectories)
            .Append(Path.Join(app, "Theme", "Styles.axaml"))
            .Where(f => !exceptions.Contains(Path.GetFileName(f)));

        return files.SelectMany(f => File.ReadLines(f).Select((line, i) => $"{Path.GetFileName(f)}:{i + 1}: {line.Trim()}"));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Join(dir.FullName, "LageBuch.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("LageBuch.sln not found above " + AppContext.BaseDirectory);
    }
}
