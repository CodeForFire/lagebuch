using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Theme;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

// #1106: the banner over an Einsatz whose file was damaged. FakeStore, FakeDialogs, FixedClock,
// NoopTicker, NoopAlarmService are shared from WorkspaceAcceptanceTests.cs.
public class DamageBannerTests
{
    private static readonly string[] AllAreas =
    [
        "Einsatzdaten", "Checkliste", "ETB", "Funktionen", "Kräfte", "Atemschutz", "Protokoll", "Erinnerungen", "Dateien",
        "Gasmessung", "Aufgaben", "Beteiligte", "Lagemeldungen", "Ausgabe", "Führung", "Lagekarte",
    ];

    [AvaloniaFact]
    public void A_healthy_file_shows_no_banner()
    {
        using var vm = Open();
        var window = Show(vm, 1280, 700);

        Assert.False(Banner(window).IsVisible);
        Capture(window, "damage-before.png");
        window.Close();
    }

    [AvaloniaFact]
    public void The_banner_stays_until_it_is_acknowledged()
    {
        using var vm = Open("Einsatzdaten", "ETB");
        var window = Show(vm, 1280, 700);

        Assert.True(Banner(window).IsVisible);
        Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ContinueEditingButton").IsVisible);
        Capture(window, "damage-after.png");

        Button(window).Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(Banner(window).IsVisible);
        window.Close();
    }

    // Every area damaged at once is the longest the text gets.
    [AvaloniaTheory]
    [InlineData(412, 915, 1.0)]
    [InlineData(412, 915, 1.3)]
    [InlineData(412, 915, 2.0)]
    [InlineData(915, 412, 1.0)]
    [InlineData(1280, 800, 2.0)]
    public void However_much_is_damaged_the_text_the_button_and_the_module_stay_on_screen(double width, double height, double scale)
    {
        TypeScale.Apply(Application.Current!, scale);
        try
        {
            using var vm = Open(AllAreas);
            var window = Show(vm, width, height, scale > 1.1 ? ["touch", "large-text"] : ["touch"]);
            Capture(window, $"damage-all-{width}-{scale}.png");

            var text = Banner(window).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DamageNoticeText");
            Assert.DoesNotContain(text.TextLayout.TextLines, l => l.HasCollapsed);
            var button = Button(window);
            var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window)!.Value;
            Assert.True(corner.X <= width, $"Der Knopf endet rechts bei {corner.X}.");
            Assert.True(corner.Y <= height * 0.7, $"Der Knopf endet unten bei {corner.Y}.");
            window.Close();
        }
        finally
        {
            TypeScale.Apply(Application.Current!, 1.0);
        }
    }

    private static IncidentWorkspaceViewModel Open(params string[] damagedAreas)
    {
        var clock = new FixedClock();
        var started = Incident.Start(clock, new SessionOperator("Muster", "FFB 12/1"), "B 3");
        var store = new FakeStore();
        store.Save("/x.lagebuch", Incident.Rehydrate(
            started.Id,
            started.StartedAt,
            started.State,
            null,
            started.Keyword,
            null,
            null,
            null,
            null,
            null,
            [],
            started.Journal,
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            damagedAreas: damagedAreas));
        return new IncidentWorkspaceViewModel(
            LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch"),
            clock,
            new NoopTicker(),
            MasterDataSet.Empty,
            new FakeDialogs(),
            new NoopAlarmService(),
            new NoopIncidentHostController());
    }

    private static Window Show(IncidentWorkspaceViewModel vm, double width, double height, params string[] classes)
    {
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = width, Height = height };
        window.Classes.AddRange(classes);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Border Banner(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DamageBanner");

    private static Button Button(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DismissDamageNoticeButton");

    private static void Capture(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (string.IsNullOrWhiteSpace(dir))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(dir, name));
    }
}
