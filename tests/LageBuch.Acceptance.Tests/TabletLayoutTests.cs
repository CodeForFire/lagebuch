using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Theme;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain.Leadership;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

// A 10" tablet in landscape as it reports itself: 1280x776dp below the status bar, the font size one
// step up, every target 48 high. There the header took 243dp and the Lagekarte a quarter of the screen.
public sealed class TabletLayoutTests : IDisposable
{
    public TabletLayoutTests() => TypeScale.Apply(Application.Current!, 1.1);

    public void Dispose() => TypeScale.Apply(Application.Current!, 1.0);

    private static (Window Window, IncidentWorkspaceViewModel Vm) Show(bool touch = true)
    {
        var vm = WorkspaceRenderHelper.BuildEditableWorkspaceWithAllBars(
            withOverdueTask: true,
            remoteHost: "192.168.1.27:5859",
            seed: s => s.AddCommandNode(CommandNodeKind.Abschnitt, "Abschnitt 1 Nord"));
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = vm }, Width = 1280, Height = 776 };
        window.Classes.Add("wide-window");
        window.Classes.Set("touch", touch);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static T Named<T>(Window window, string name)
        where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Rect Place(Window window, string name)
    {
        var control = Named<Control>(window, name);
        return new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
    }

    private static void ShowMap(Window window)
    {
        WorkspaceRenderHelper.SelectTab(window, "FÜHRUNG");
        var tabs = WorkspaceRenderHelper.LeadershipTabStrip(window);
        tabs.SelectedIndex = LeadershipTabsViewModel.MapTab;
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, IncidentWorkspaceViewModel Vm) ShowEtb(bool touch = true)
    {
        var (window, vm) = Show(touch);
        foreach (var text in new[] { "Lage auf Sicht: Rauch aus dem Dachgeschoss", "Wasserversorgung steht", "Menschenrettung abgeschlossen", "Nachlöscharbeiten laufen" })
        {
            vm.Etb.NewFrom = AnonymizedExampleData.CallSign;
            vm.Etb.NewText = text;
            vm.Etb.AddEntryCommand.Execute(null);
        }

        WorkspaceRenderHelper.SelectTab(window, "ETB");
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static int WholeRows(Window window, string grid)
    {
        var area = Place(window, grid);
        return Named<DataGrid>(window, grid).GetVisualDescendants().OfType<DataGridRow>()
            .Count(r => r.IsEffectivelyVisible && r.TranslatePoint(new Point(0, r.Bounds.Height), window)!.Value.Y <= area.Bottom + 1);
    }

    // A button that no longer fits is cut at the dock's edge, which is not the screen's.
    private static void AssertButtonsFit(Window window, string fields)
    {
        var row = Named<Control>(window, fields);
        var edge = row.TranslatePoint(new Point(row.Bounds.Width, 0), window)!.Value.X;
        var parent = Assert.IsAssignableFrom<Control>(row.Parent);
        edge = Math.Min(edge, parent.TranslatePoint(new Point(parent.Bounds.Width, 0), window)!.Value.X);
        var buttons = row.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible && b.Classes.Contains("dock-action")).ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b =>
        {
            var right = b.TranslatePoint(new Point(b.DesiredSize.Width, 0), window)!.Value.X;
            Assert.True(right <= edge + 1, $"{b.Name} ends at {right:0}, its dock at {edge:0}.");
        });
    }

    // Diagnostic only: set RENDER_OUT to a directory to get the pull request's screenshots.
    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("RENDER_OUT") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, name));
        }
    }

    [AvaloniaFact]
    public void A_joined_tablet_keeps_the_Einsatz_on_one_header_line_and_still_names_the_host()
    {
        var (window, _) = Show();

        Assert.False(Named<LeadTrailPanel>(window, "HeaderIdentityLine").IsWrapped);
        Assert.Contains(
            Named<Panel>(window, "ConnectedHostReadout").GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == "192.168.1.27:5859");
    }

    [AvaloniaFact]
    public void Due_Meldungen_share_a_row_and_the_Rueckzugsalarm_keeps_its_own()
    {
        var (window, _) = Show();

        var alarm = Place(window, "ScbaAlarmBar");
        var control = Place(window, "ScbaControlBar");
        var task = Place(window, "TaskDueBar");
        Capture(window, "tablet-header.png");

        Assert.Equal(control.Y, task.Y, precision: 0);
        Assert.True(control.Right < task.X, $"{control} and {task} overlap.");
        Assert.True(alarm.Width > control.Width + task.Width, $"The Rückzugsalarm is {alarm.Width} wide.");
        Assert.True(alarm.Bottom <= control.Y, "The Rückzugsalarm comes first.");
    }

    [AvaloniaFact]
    public void On_the_desktop_every_Meldung_keeps_a_full_row()
    {
        var (window, _) = Show(touch: false);

        Assert.Equal(Place(window, "ScbaAlarmBar").Width, Place(window, "ScbaControlBar").Width, precision: 0);
        Assert.True(Place(window, "TaskDueBar").Y > Place(window, "ScbaControlBar").Y);
    }

    [AvaloniaFact]
    public void Folding_the_panel_away_gives_its_width_to_the_map()
    {
        var (window, vm) = Show();
        ShowMap(window);
        var before = Place(window, "MapArea");
        Capture(window, "tablet-map.png");

        vm.Lagekarte.TogglePanelCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Capture(window, "tablet-map-panel-folded.png");

        Assert.True(Place(window, "MapArea").Width >= before.Width + 300, "The map did not grow by the panel.");
    }

    [AvaloniaFact]
    public void Every_map_button_stays_on_a_map_too_low_for_one_column()
    {
        var (window, _) = Show();
        window.Height = 600;
        ShowMap(window);

        var map = Place(window, "MapArea");
        var buttons = Named<WrapPanel>(window, "MapButtons").Children.Where(b => b.IsVisible).ToList();
        Assert.True(map.Height < buttons.Sum(b => b.Bounds.Height), "The map is high enough for one column.");
        Assert.All(buttons, b => Assert.True(
            b.TranslatePoint(new Point(0, b.Bounds.Height), window)!.Value.Y <= map.Bottom && b.Bounds.Height >= 48,
            $"{b.Name} ends below the map."));
    }

    [AvaloniaFact]
    public void In_full_screen_the_map_takes_the_screen_and_the_Rueckzugsalarm_stays()
    {
        var (window, vm) = Show();
        ShowMap(window);

        vm.Lagekarte.ToggleFullScreenCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Capture(window, "tablet-map-full-screen.png");

        var map = Place(window, "MapArea");
        Assert.True(map.Width > 1270, $"The map is {map.Width} wide.");
        Assert.True(map.Bottom > 770, $"The map ends at {map.Bottom}.");
        Assert.True(map.Width * map.Height > 0.75 * 1280 * 776, $"The map is only {map.Size}.");
        Assert.True(Named<Border>(window, "ScbaAlarmBar").IsEffectivelyVisible);
        Assert.False(Named<Border>(window, "ActionFooter").IsEffectivelyVisible);
        Assert.True(Named<Button>(window, "FullScreenButton").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Jumping_from_the_Rueckzugsalarm_ends_full_screen_and_brings_the_rail_back()
    {
        var (window, vm) = Show();
        ShowMap(window);
        vm.Lagekarte.ToggleFullScreenCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        vm.Scba.ShowAlarmingTruppCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.IsMapFullScreen);
        Assert.True(Named<Border>(window, "ActionFooter").IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<TabItem>(), t => t.IsEffectivelyVisible && t.DataContext is WorkspaceNavItemViewModel);
    }

    [AvaloniaFact]
    public void Full_screen_hides_the_command_bar_and_leaving_it_brings_it_back()
    {
        var shell = ShellHarness.ShowIncident();
        var bar = Named<Border>(shell.Window, "CommandBar");
        var workspace = shell.Workspace;
        workspace.SelectedNavItem = workspace.NavItems.Single(item => ReferenceEquals(item.Content, workspace.LeadershipTabs));
        Dispatcher.UIThread.RunJobs();
        workspace.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.MapTab;
        Dispatcher.UIThread.RunJobs();
        Assert.True(bar.IsVisible);

        workspace.Lagekarte.ToggleFullScreenCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(bar.IsVisible);
        Assert.Equal(LeadershipTabsViewModel.MapTab, workspace.LeadershipTabs.SelectedTabIndex);
        Capture(shell.Window, "shell-full-screen.png");

        workspace.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.ForcesTab;
        Dispatcher.UIThread.RunJobs();
        Assert.True(bar.IsVisible);
        shell.Window.Close();
    }

    [AvaloniaFact]
    public void The_ETB_shows_at_least_three_entries_above_its_input_dock()
    {
        var (window, _) = ShowEtb();
        Capture(window, "tablet-etb.png");

        var rows = WholeRows(window, "EtbGrid");
        Assert.True(rows >= 3, $"Only {rows} entries are visible.");
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.1)]
    [InlineData(1.2)]
    public void Every_button_of_the_ETB_and_Aufgaben_docks_can_be_read(double scale)
    {
        TypeScale.Apply(Application.Current!, scale);
        var (window, vm) = ShowEtb();
        window.Classes.Set("large-text", scale > 1.1);
        Dispatcher.UIThread.RunJobs();
        AssertButtonsFit(window, "DockFields");
        vm.Etb.Entries[0].BeginEditCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        AssertButtonsFit(window, "EditFields");
        Capture(window, $"tablet-etb-edit-{scale}.png");
        vm.Etb.CancelEditCommand.Execute(null);

        WorkspaceRenderHelper.SelectTab(window, "AUFGABEN");
        Dispatcher.UIThread.RunJobs();
        Capture(window, $"tablet-tasks-{scale}.png");
        AssertButtonsFit(window, "DockFields");
        vm.Tasks.Rows[0].BeginEditCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Capture(window, $"tablet-tasks-edit-{scale}.png");
        AssertButtonsFit(window, "EditFields");
    }

    // Entries must not be missing without the screen saying why.
    [AvaloniaFact]
    public void The_filter_button_opens_the_filters_and_names_the_one_in_force()
    {
        var (window, vm) = ShowEtb();
        var button = Named<Button>(window, "EtbFilterButton");
        Assert.True(button.IsEffectivelyVisible);
        Assert.False(Named<CheckBox>(window, "HideSystemCheckBox").IsEffectivelyVisible);
        Assert.False(Named<DockPanel>(window, "SectionFilterBar").IsEffectivelyVisible);
        Assert.DoesNotContain("active", button.Classes);

        var flyout = Assert.IsType<Flyout>(button.Flyout);
        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var choices = Assert.IsType<StackPanel>(flyout.Content);
        var section = choices.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Abschnitt 1 Nord");
        Assert.True(section.Bounds.Height >= 48, $"The Abschnitt is {section.Bounds.Height} high.");
        section.Command?.Execute(null);
        choices.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Content as string == "Nur Lagemeldungen").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Capture(window, "tablet-etb-filter.png");

        Assert.Empty(vm.Etb.Entries);
        Assert.Contains("active", button.Classes);
        Assert.Contains(button.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "FILTER: Abschnitt 1 Nord, Lagemeldungen");
        window.Close();
    }

    [AvaloniaFact]
    public void On_the_desktop_the_ETB_filters_stay_spelled_out()
    {
        var (window, _) = ShowEtb(touch: false);

        Assert.False(Named<Button>(window, "EtbFilterButton").IsEffectivelyVisible);
        Assert.True(Named<CheckBox>(window, "OnlySituationReportsCheckBox").IsEffectivelyVisible);
        Assert.True(Named<CheckBox>(window, "HideMeasurementsCheckBox").IsEffectivelyVisible);
        Assert.True(Named<CheckBox>(window, "HideSystemCheckBox").IsEffectivelyVisible);
        Assert.True(Named<DockPanel>(window, "SectionFilterBar").IsEffectivelyVisible);
        Capture(window, "desktop-etb.png");
    }

    // 1080 is the width the desktop window opens at.
    [AvaloniaTheory]
    [InlineData(1080)]
    [InlineData(1280)]
    [InlineData(1920)]
    public void On_the_desktop_every_button_of_the_Aufgaben_docks_can_be_read(double width)
    {
        TypeScale.Apply(Application.Current!, 1.0);
        var (window, vm) = Show(touch: false);
        window.Width = width;
        WorkspaceRenderHelper.SelectTab(window, "AUFGABEN");
        Dispatcher.UIThread.RunJobs();
        Capture(window, $"desktop-tasks-{width}.png");
        AssertButtonsFit(window, "DockFields");
        Assert.Equal(width > 1900, SameLine(window, "ImportanceBox", "TaskNewTextBox"));

        vm.Tasks.Rows[0].BeginEditCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Capture(window, $"desktop-tasks-edit-{width}.png");
        AssertButtonsFit(window, "EditFields");
        Assert.True(Place(window, "EditExtendTimerButton").Right <= Place(window, "TaskEditPanel").Right, "+5 MIN is cut off.");
        Assert.Equal(width > 1900, SameLine(window, "EditImportanceBox", "EditTextBox"));
        window.Close();
    }

    private static bool SameLine(Window window, string first, string second) =>
        Math.Abs(Place(window, first).Center.Y - Place(window, second).Center.Y) < 10;
}
