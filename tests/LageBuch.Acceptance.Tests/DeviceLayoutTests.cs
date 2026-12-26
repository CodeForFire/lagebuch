using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Theme;
using LageBuch.App.Shared.Views;

namespace LageBuch.Acceptance.Tests;

// What the Android head asks of every module: thumb-sized controls (#1062), text at the device's
// font size (#1060) and no motion when the device wants none (#1061).
public class DeviceLayoutTests
{
    private const double TouchHeight = 48;

    [AvaloniaTheory]
    [InlineData(412, 915)]
    [InlineData(1280, 800)]
    public void On_a_touch_device_every_control_is_a_thumb_target(double width, double height) =>
        AssertNone(Visit(width, height, 1.0, TooSmall, "touch"));

    [AvaloniaTheory]
    [InlineData(412, 915, 1.0)]
    [InlineData(412, 915, 1.3)]
    [InlineData(412, 915, 2.0)]
    [InlineData(1280, 800, 1.3)]
    [InlineData(1280, 800, 2.0)]
    public void At_the_devices_font_size_no_text_is_cut_and_no_button_leaves_the_screen(double width, double height, double scale) =>
        AssertNone(Visit(width, height, scale, w => CutText(w).Concat(OffScreen(w)), "touch"));

    [AvaloniaFact]
    public void With_animations_removed_nothing_moves() =>
        AssertNone(Visit(412, 915, 1.0, Moving, "touch", "reduce-motion"));

    // The other half: the test above must not pass because nothing ever moves.
    [AvaloniaFact]
    public void Without_the_setting_a_button_still_fades() =>
        Assert.Contains(Visit(412, 915, 1.0, Moving, "touch"), m => m.Contains("Button", StringComparison.Ordinal));

    // Android builds the view first; the font size arrives with the view model.
    [AvaloniaFact]
    public void A_shell_built_before_the_font_size_is_known_still_lays_out_for_it()
    {
        var shell = ShellHarness.ShowHome();
        var view = new MainView();
        TypeScale.Apply(Application.Current!, 1.3);
        try
        {
            view.AttachViewModel(shell.Main);
            Assert.Contains("large-text", view.Classes);
        }
        finally
        {
            TypeScale.Apply(Application.Current!, 1.0);
            shell.Window.Close();
        }
    }

    private static List<string> Visit(double width, double height, double scale, Func<Window, IEnumerable<string>> check, params string[] classes)
    {
        var found = new List<string>();
        void Look(Window window, string stop)
        {
            Dispatcher.UIThread.RunJobs();
            found.AddRange(check(window).Select(f => $"{stop}: {f}"));
            Save(window, $"{width}-{scale}-{stop}");
        }

        TypeScale.Apply(Application.Current!, scale);
        if (scale > 1.1)
        {
            classes = [.. classes, "large-text"];
        }

        // As MainView sets them; the walk shows the modules without it.
        if (width > 640)
        {
            classes = [.. classes, "wide-window"];
        }

        try
        {
            using (var demo = new DemoFlowRenderTests())
            {
                demo.Walk(width, height, Look, classes);
            }

            var shell = ShellHarness.ShowHome();
            shell.Window.Width = width;
            shell.Window.Height = height;
            shell.Window.Classes.AddRange(classes);
            Look(shell.Window, "home-shell.png");
            shell.Main.ShowAboutCommand.Execute(null);
            Look(shell.Window, "about.png");
            shell.Window.Close();
        }
        finally
        {
            TypeScale.Apply(Application.Current!, 1.0);
        }

        return found.Distinct().ToList();
    }

    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("RENDER_DEVICE_OUT") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, name));
        }
    }

    // Assert.Empty prints only the first few.
    private static void AssertNone(List<string> found) =>
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));

    // Buttons and fields a person aims at. A part of another control (the arrow in a ComboBox, a
    // scroll bar's ends) is reached through that control.
    private static IEnumerable<Control> Targets(Window window) =>
        window.GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or TextBox or ComboBox or AutoCompleteBox or NumericUpDown)
            .Where(c => c.IsEffectivelyVisible && c.TemplatedParent is null && c.Bounds.Width > 0);

    private static IEnumerable<string> TooSmall(Window window) =>
        Targets(window)
            .Select(c => (Control: c, Size: Reachable(c)))
            .Where(t => t.Size.Height < TouchHeight - 0.5 || (IsIconOnly(t.Control) && t.Size.Width < TouchHeight - 0.5))
            .Select(t => $"{Describe(t.Control)} is {t.Size.Width:0}x{t.Size.Height:0}");

    // A grid's row has a height of its own and cuts off what is taller.
    private static Size Reachable(Control control) =>
        control.FindAncestorOfType<DataGridCell>() is { } cell && control.TranslatePoint(default, cell) is { } at
            ? new Rect(at, control.Bounds.Size).Intersect(new Rect(cell.Bounds.Size)).Size
            : control.Bounds.Size;

    private static bool IsIconOnly(Control control) =>
        control is Button { Content: PathIcon };

    private static IEnumerable<string> CutText(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text) && t.Bounds.Width > 0)
            .Where(t => t.GetVisualAncestors().All(a => a.Bounds.Height > 0)) // folded away on purpose
            .Where(t => IsCutBelow(t) || (t.TextWrapping == TextWrapping.NoWrap && t.TextTrimming == TextTrimming.None
                && t.TextLayout.Width > t.Bounds.Width + 1 && t.FindAncestorOfType<DataGrid>() is null))
            .Select(t => $"text \"{t.Text}\" needs {t.TextLayout.Width:0}x{t.TextLayout.Height:0}, has {t.Bounds.Width:0}x{t.Bounds.Height:0}");

    // By its own box, or by the box of the button around it.
    private static bool IsCutBelow(TextBlock text) =>
        text.TextLayout.Height > text.Bounds.Height + 1
        || (text.FindAncestorOfType<Button>() is { } button && text.TextLayout.Height > button.Bounds.Height + 1);

    private static IEnumerable<string> OffScreen(Window window) =>
        Targets(window)
            .Concat(window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text) && t.FindAncestorOfType<Button>() is null))
            .Where(c => !ScrollsSideways(c) && c.TranslatePoint(new Point(c.Bounds.Width, 0), window) is { } right && right.X > window.Bounds.Width + 1)
            .Select(c => $"{Describe(c)} leaves the screen");

    private static bool ScrollsSideways(Control control) =>
        control.GetVisualAncestors().Any(a => a is DataGrid
            || a is ScrollViewer { HorizontalScrollBarVisibility: not ScrollBarVisibility.Disabled });

    private static IEnumerable<string> Moving(Window window) =>
        window.GetVisualDescendants().OfType<Animatable>()
            .Where(a => a.Transitions is { Count: > 0 })
            .Select(a => $"{a.GetType().Name} {(a as Control)?.Name} moves");

    private static string Describe(Control control) =>
        $"{control.GetType().Name} \"{(control as TextBlock)?.Text ?? control.Name ?? (control as ContentControl)?.Content as string ?? string.Join(' ', control.Classes)}\"";
}
