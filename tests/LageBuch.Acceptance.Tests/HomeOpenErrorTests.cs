using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

// The Home screen must report a failed open instead of taking the app down with it. These pin
// the banner's visibility and, just as importantly, that its message wraps inside the content
// column -- a horizontal StackPanel measures children at infinite width, which silently let the
// banner run off the right edge of the window.
public class HomeOpenErrorTests
{
    private sealed class Md : IMasterDataProvider
    {
        // `Empty with` rather than the positional constructor: master data gains fields often
        // enough that spelling every one out here just breaks the build on the next addition.
        public MasterDataSet Get() => MasterDataSet.Empty with { Roles = new[] { new Role("EL") } };

        public void Save(MasterDataSet set)
        {
        }
    }

    private sealed class SeededRecent : IRecentFilesStore
    {
        private readonly List<string> _list = new()
        {
            "/home/operator/Einsaetze/Einsatz-1234.lagebuch",
            "/home/operator/Einsaetze/Einsatz-6666.lagebuch",
            "/home/operator/Einsaetze/Einsatz5.lagebuch",
        };

        public IReadOnlyList<string> GetRecent() => _list;

        public void Add(string path)
        {
        }

        public void Remove(string path) => _list.Remove(path);
    }

    // Fails the way the real repository does for a file written by a newer build.
    private sealed class BrokenStore : IIncidentStore
    {
        public void Save(string path, Incident incident)
        {
        }

        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<string> KeepDamagedCopyAsync(string path) => throw new NotSupportedException();

        public LoadedIncident Load(string path) =>
            throw new LageBuch.Persistence.Sqlite.UnsupportedSchemaVersionException(6, 5);

        public IncidentState? TryReadState(string path) => null;

        public Task SaveFileBytesAsync(string path, string storageFileName, byte[] bytes, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SaveFileStreamAsync(string path, string storageFileName, Stream source, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<byte[]?> TryReadFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task DeleteFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public event Action<Exception>? SaveFailed
        {
            add { }
            remove { }
        }

        public event Action? SaveSucceeded
        {
            add { }
            remove { }
        }
    }

    private static (Window Window, HomeViewModel Vm) ShowHome(bool triggerError, string? renderTo = null, double width = 1100, string? lastCrashReport = null, bool canShareFiles = false)
    {
        var vm = new HomeViewModel(
            new BrokenStore(),
            new Md(),
            new SeededRecent(),
            new FakeDialogs { CanShareFiles = canShareFiles },
            new FixedClock(),
            new ManualTicker(),
            new NoopAlarmService(),
            new NoopIncidentHostController(),
            "1.0.0",
            lastCrashReport: lastCrashReport);
        if (triggerError)
        {
            vm.OpenRecentCommand.Execute("/home/operator/Einsaetze/Einsatz-1234.lagebuch");
        }

        // Hosted in a "Shell" container like MainView's root, so HomeView's phone query applies.
        var shell = new Panel { Children = { new HomeView { DataContext = vm } } };
        Container.SetName(shell, "Shell");
        Container.SetSizing(shell, ContainerSizing.Width);
        var window = new Window { Content = shell, Width = width, Height = 820 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Opt-in PNG capture for PR screenshots; skipped in a normal test run.
        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (renderTo is not null && !string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            using var frame = window.CaptureRenderedFrame()!;
            frame.SavePng(Path.Join(dir, renderTo));
        }

        return (window, vm);
    }

    private static Border Banner(Window window) =>
        window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "OpenErrorBanner");

    // #300: the start after a crash names the report; the path is long, so the notice has to wrap
    // inside the column on a phone as well, and AUSBLENDEN takes it away.
    [AvaloniaFact]
    public void The_start_after_a_crash_shows_a_wrapping_notice_that_can_be_dismissed()
    {
        const string report = "/home/operator/.config/Lagebuch/crashes/crash-20261018-093000123.txt";
        foreach (var (width, png) in new[] { (1100.0, "home-crash-notice.png"), (412.0, "home-crash-notice-phone.png") })
        {
            var (window, vm) = ShowHome(triggerError: false, renderTo: png, width: width, lastCrashReport: report);
            var banner = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "CrashNoticeBanner");

            Assert.True(banner.IsEffectivelyVisible);
            Assert.True(banner.Bounds.Width <= width, $"the crash notice is {banner.Bounds.Width:F0}px wide in a {width:F0}px window");

            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DismissCrashNoticeButton").Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(vm.CrashNotice);
            Assert.False(banner.IsVisible);
        }
    }

    // #636: on desktop the path is the way to the report, so there is nothing to share.
    [AvaloniaFact]
    public void The_crash_notice_on_desktop_offers_no_share_button()
    {
        var (window, _) = ShowHome(triggerError: false, lastCrashReport: "/home/operator/.config/Lagebuch/crashes/crash-1.txt");

        Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ShareCrashReportButton").IsVisible);
    }

    // #636: on a phone the report sits where no file manager reaches it, so the notice drops the
    // path and TEILEN sits beside AUSBLENDEN, both inside the banner.
    [AvaloniaFact]
    public void The_crash_notice_on_a_device_that_shares_files_offers_teilen_beside_ausblenden()
    {
        const string report = "/data/user/0/de.codeforfire.lagebuch.app/files/crashes/crash-20261018-093000123.txt";
        var (window, vm) = ShowHome(triggerError: false, renderTo: "home-crash-notice-share-phone.png", width: 412, lastCrashReport: report, canShareFiles: true);
        var banner = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "CrashNoticeBanner");
        var share = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ShareCrashReportButton");
        var dismiss = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DismissCrashNoticeButton");

        Assert.DoesNotContain(report, vm.CrashNotice, StringComparison.Ordinal);
        Assert.True(share.IsEffectivelyVisible);
        Assert.True(dismiss.IsEffectivelyVisible);
        Assert.True(banner.Bounds.Width <= 412, $"the crash notice is {banner.Bounds.Width:F0}px wide in a 412px window");
        var shareRight = share.TranslatePoint(new Point(share.Bounds.Width, 0), banner)?.X ?? double.MaxValue;
        var dismissRight = dismiss.TranslatePoint(new Point(dismiss.Bounds.Width, 0), banner)?.X ?? double.MaxValue;
        Assert.True(shareRight <= banner.Bounds.Width && dismissRight <= banner.Bounds.Width, "TEILEN and AUSBLENDEN fit inside the banner");
    }

    [AvaloniaFact]
    public void No_banner_until_an_open_fails()
    {
        var (window, vm) = ShowHome(triggerError: false, renderTo: "home-before.png");

        Assert.Null(vm.OpenError);
        Assert.False(Banner(window).IsVisible);
    }

    [AvaloniaFact]
    public void A_failed_open_shows_the_banner_without_taking_the_app_down()
    {
        var (window, vm) = ShowHome(triggerError: true, renderTo: "home-after.png");

        Assert.NotNull(vm.OpenError);
        var banner = Banner(window);
        Assert.True(banner.IsVisible);

        // The window survived and still shows the recent list underneath.
        Assert.Equal(3, window.GetVisualDescendants().OfType<ListBox>().First().ItemCount);
    }

    // Issue #197: the ⚠ error banner and the "↩ Doppelklick zum Öffnen" hint used to be Unicode
    // text on a TextBlock, which defaults to Barlow -- a font that carries neither codepoint. Now
    // PathIcons like the ETB grid's row actions, so the icons come from bundled vector data.
    [AvaloniaFact]
    public void Error_banner_and_recent_files_hint_render_laid_out_icons()
    {
        var (window, _) = ShowHome(triggerError: true);

        var banner = Banner(window);
        var bannerIcon = Assert.Single(banner.GetVisualDescendants().OfType<PathIcon>());
        Assert.True(bannerIcon.Bounds.Width > 0, "the error banner icon has zero width -- nothing is drawn");

        var hint = window.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "RecentFilesHint");
        var hintIcon = Assert.Single(hint.GetVisualDescendants().OfType<PathIcon>());
        Assert.True(hintIcon.Bounds.Width > 0, "the recent-files hint icon has zero width -- nothing is drawn");
    }

    // #262 UX: a visible "ÖFFNEN" affordance alongside the pre-existing double-click, following
    // the same ReflectionBinding-to-parent-DataContext pattern as FilesView/LinksView's row
    // ÖFFNEN buttons (OpenRecentCommand lives on HomeViewModel, not on the row's own DataContext).
    [AvaloniaFact]
    public void Recent_row_exposes_an_open_button_bound_to_OpenRecentCommand()
    {
        var (window, vm) = ShowHome(triggerError: false, renderTo: "home-open-button-after.png");

        var buttons = window.GetVisualDescendants().OfType<Button>()
            .Where(b => (b.Content as string) == "ÖFFNEN")
            .ToList();

        // One button per recent-incident row, each with its own resolved command -- proves the
        // ReflectionBinding actually found OpenRecentCommand rather than silently no-op'ing.
        Assert.Equal(vm.RecentFiles.Count, buttons.Count);
        Assert.All(buttons, b => Assert.NotNull(b.Command));

        var target = vm.RecentFiles[0];
        var button = Assert.Single(buttons, b => Equals(b.CommandParameter, target.Path));

        button.Command!.Execute(button.CommandParameter);

        // BrokenStore fails to load any path, so a successful invocation is observable the same
        // way the existing double-click-driven failure is (see A_failed_open_shows_the_banner...).
        Assert.NotNull(vm.OpenError);
    }

    // #543: Enter on the selected row opens it, as a double-click and its ÖFFNEN button do.
    [AvaloniaFact]
    public void Enter_on_a_selected_recent_file_opens_it()
    {
        var (window, vm) = ShowHome(triggerError: false);
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "RecentList");
        list.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.IsAssignableFrom<Control>(list.ContainerFromIndex(1)).Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();

        window.Press(PhysicalKey.Enter);

        // BrokenStore fails every load, so the open is observable as its banner.
        Assert.NotNull(vm.OpenError);
        Assert.Contains("Einsatz-6666", vm.OpenError, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void The_message_wraps_inside_the_content_column()
    {
        var (window, _) = ShowHome(triggerError: true);
        var banner = Banner(window);
        var message = window.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Name == "OpenErrorMessage");

        // Measure the text, not the Border: the Border is capped by the column's MaxWidth and
        // stays 720px wide even when the text spills straight out of it, so asserting on the
        // Border passes against the very layout this guards.
        var messageRight = message.TranslatePoint(new Point(message.Bounds.Width, 0), window)!.Value.X;
        var bannerRight = banner.TranslatePoint(new Point(banner.Bounds.Width, 0), window)!.Value.X;

        Assert.True(
            messageRight <= bannerRight,
            $"message runs to x={messageRight} but the banner ends at x={bannerRight} — it is not wrapping");
        Assert.True(
            message.Bounds.Height > 30,
            $"message is {message.Bounds.Height}px tall — it did not wrap onto a second line");
    }

    private static List<Button> RemoveButtons(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RemoveRecentButton").ToList();

    // #481: every row can be taken off the list, and the icon-only button says so to a screen reader.
    [AvaloniaFact]
    public void Each_recent_row_has_a_named_remove_button()
    {
        var (window, vm) = ShowHome(triggerError: false, renderTo: "home-remove-after.png");

        var buttons = RemoveButtons(window);

        Assert.Equal(vm.RecentFiles.Count, buttons.Count);
        Assert.All(buttons, b =>
        {
            Assert.NotNull(b.Command);
            Assert.Equal("Aus der Liste entfernen", AutomationProperties.GetName(b));
        });
    }

    [AvaloniaFact]
    public void Clicking_remove_takes_the_row_off_the_list()
    {
        var (window, vm) = ShowHome(triggerError: false);
        var target = vm.RecentFiles[0].Path;
        var button = Assert.Single(RemoveButtons(window), b => Equals(b.CommandParameter, target));

        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(vm.RecentFiles, f => f.Path == target);
        Assert.Equal(2, window.GetVisualDescendants().OfType<ListBox>().First().ItemCount);
    }

    // The rows are already tight on a phone: a second button must not push ÖFFNEN out of the row
    // or squeeze the file name to nothing.
    [AvaloniaFact]
    public void At_phone_width_both_row_buttons_stay_inside_the_row()
    {
        var (window, _) = ShowHome(triggerError: false, renderTo: "home-remove-phone.png", width: 412);

        foreach (var item in window.GetVisualDescendants().OfType<ListBoxItem>())
        {
            var right = item.TranslatePoint(new Point(item.Bounds.Width, 0), window)!.Value.X;
            var buttons = item.GetVisualDescendants().OfType<Button>().ToList();
            Assert.Equal(2, buttons.Count);
            foreach (var button in buttons)
            {
                var buttonRight = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
                Assert.True(buttonRight <= right + 1.0, $"a row button ends at x={buttonRight} but the row at x={right}");
            }

            // The name's own column, not the TextBlock: a short name is legitimately narrow.
            var nameColumn = item.GetVisualDescendants().OfType<TextBlock>().First().GetVisualParent<StackPanel>()!;
            Assert.True(nameColumn.Bounds.Width > 200, $"the file name gets only {nameColumn.Bounds.Width}px");
        }
    }

    [AvaloniaFact]
    public void A_failed_open_offers_removal_in_the_banner()
    {
        var (window, vm) = ShowHome(triggerError: true, renderTo: "home-remove-banner.png");
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RemoveFailedRecentButton");

        Assert.True(button.IsEffectivelyVisible);

        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.False(Banner(window).IsVisible);
        Assert.DoesNotContain(vm.RecentFiles, f => f.Path == "/home/operator/Einsaetze/Einsatz-1234.lagebuch");
    }
}
