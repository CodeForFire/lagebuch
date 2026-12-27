using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

internal static class WorkspaceRenderHelper
{
    public static MasterDataSet MasterData() => Md();

    private static MasterDataSet Md() => MasterDataSet.Empty with
    {
        Roles = new[] { new Role("EL") },
        ChecklistTemplates = ChecklistTemplate.AufbauAbbau(
            new[]
            {
                new ChecklistTemplateItem("Aufstellort ELW weit genug weg um nicht zu behindern?", true),
                new ChecklistTemplateItem("Bei BEIDEN Funkgeräten über die Bedienteile am Armaturenbrett die Lautstärke auf 0 gestellt?", false),
                new ChecklistTemplateItem("Rote Kennleuchte ein, Blaulicht aus?", false),
                new ChecklistTemplateItem("PC eingeschaltet und VPN Verbindung aktiviert?", false),
                new ChecklistTemplateItem("Kopfdaten ETB ausgefüllt (Einsatzort, Bearbeiter)?", false),
            },
            new[] { new ChecklistTemplateItem("Fahrzeug abgerüstet und einsatzbereit?", true) }),
        TruppTypes = new[] { new TruppType("Angriffstrupp"), new TruppType("Sicherheitstrupp"), new TruppType("CSA-Trupp", 3, 20, NamedByNumber: true) },
        UnitStatus = new[] { "Alarmiert", "Auf Anfahrt", "Bereitstellungsraum", "Im Einsatz" },

        // Wachen and Funkrufnamen suggestions derive from the vehicles (and the roster below).
        Vehicles = AnonymizedExampleData.Vehicles,
        Links = AnonymizedExampleData.Links,

        // Fictional roster: the real personnel.json is gitignored, so tests supply their own
        // (#137: same anonymized fixture the app's own placeholders are built from).
        Personnel = AnonymizedExampleData.Personnel,
        Premises = AnonymizedExampleData.Premises,
    };

    public static IncidentWorkspaceViewModel BuildEditableWorkspaceWithAllBars(
        IIncidentHostController? host = null,
        bool withOverdueTask = false,
        FixedClock? clock = null,
        IReadOnlyList<Domain.CoMeasurement.GasDefinition>? gases = null,
        string? remoteHost = null,
        Action<LocalIncidentSession>? seed = null)
    {
        // Passed in by a test that has to move time on after the bars are up (#539).
        clock ??= new FixedClock();
        var checklistAufbau = new[]
        {
            ("Aufstellort ELW weit genug weg um nicht zu behindern?", true),
            ("Bei BEIDEN Funkgeräten über die Bedienteile am Armaturenbrett die Lautstärke auf 0 gestellt?", false),
            ("Rote Kennleuchte ein, Blaulicht aus?", false),
            ("PC eingeschaltet und VPN Verbindung aktiviert?", false),
            ("Kopfdaten ETB ausgefüllt (Einsatzort, Bearbeiter)?", false),
        };
        var checklistAbbau = new[] { ("Fahrzeug abgerüstet und einsatzbereit?", true) };

        // Keyword + Einsatznummer both set: the common post-#69 shape once ILS has called back --
        // Stichwort as the header hero, the Einsatznummer as the secondary chip beside it.
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator(AnonymizedExampleData.OperatorSurname, "FFB 12/1"),
            "/x.lagebuch",
            checklistAufbau,
            checklistAbbau,
            new IncidentNumber("B 1.2 260715 123"),
            keyword: "B3P");
        seed?.Invoke(session);
        var ticker = new ManualTicker();
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            ticker,
            gases is null ? Md() : Md() with { Gases = gases },
            new FakeDialogs(),
            new NoopAlarmService(),
            host ?? new NoopIncidentHostController(),
            remoteHost: remoteHost);

        // Drive the three header bars into their visible states (like the reported screenshot):
        //   1) ILS reminder running, 2) SCBA pressure-control due, 3) Rückzugsalarm active.
        // The ILS reminder auto-starts with the incident (no manual start).
        vm.Scba.NewDesignation = "Angriffstrupp";
        vm.Scba.NewTruppfuehrer = AnonymizedExampleData.OperatorSurname;
        vm.Scba.NewTruppmann = AnonymizedExampleData.OperatorSurnameAlt;

        // The banners lead with the Funkrufname (#417), so the fixture has to carry one --
        // without it every rendered bar falls back to the plain "Trupp N (Typ)".
        vm.Scba.NewCallSign = "Florian Musterstadt 40/1";
        vm.Scba.AddTruppCommand.Execute(null);
        var row = vm.Scba.Trupps[^1];
        row.StartCommand.Execute(null);

        // Opt-in, so the renders that predate it keep their header (#460): a task on a 5-min timer,
        // overdue once the clock advances below, and a later one listed above it, so a jump to the
        // overdue task has a wrong row to land on.
        if (withOverdueTask)
        {
            vm.Tasks.NewText = "Wasserversorgung aus Hydrant sicherstellen";
            vm.Tasks.NewAssignee = "EL";
            vm.Tasks.NewTimerMinutes = 5;
            vm.Tasks.AddTaskCommand.Execute(null);
            vm.Tasks.NewText = "Nachalarmierung prüfen";
            vm.Tasks.NewAssignee = null;
            vm.Tasks.NewUrgency = TaskUrgency.High;
            vm.Tasks.NewTimerMinutes = 60;
            vm.Tasks.AddTaskCommand.Execute(null);
        }

        // Advance past the 30-min max duration so the trupp is in Rückzugsalarm.
        clock.Now = clock.Now.AddMinutes(31);
        ticker.Pulse();

        // The advance also carried the auto-started reminder past its first interval; acknowledge it
        // so the bar shows a running countdown (not "fällig") for the composite screenshot.
        vm.Reminder!.AcknowledgeCommand.Execute(null);

        return vm;
    }

    /// <summary>The workspace's left nav rail.</summary>
    public static TabControl Tabs(Window window) =>
        ((IncidentWorkspaceView)window.Content!).GetControl<TabControl>("ModuleTabs");

    /// <summary>
    /// Selects the rail tab whose rendered header reads <paramref name="header"/>, pumping the
    /// dispatcher so that tab's content is realized.
    /// </summary>
    /// <remarks>
    /// Deliberately not <c>SelectedIndex = n</c>. The rail's contents are becoming Stammdaten --
    /// 0..n user-defined checklists, plus per-module visibility -- so a positional literal stops
    /// naming the tab it was written for, and a stale index fails as a wrong-tab assertion rather
    /// than as a missing tab. Matching on the header survives that.
    /// <para>
    /// Matched against the bound item's own Header, not against rendered text. The narrow layout
    /// hides the rail's TabItems and navigates from a bottom bar instead, so below the breakpoint
    /// there is no realized header TextBlock to read and every tab would answer "?". The item is
    /// the same at any width. Rendered text stays the fallback for a tab whose item is a bare
    /// string rather than a nav view model.
    /// </para>
    /// <para>
    /// ORGANISATION, FUNKTIONEN and KRÄFTE are tabs inside the FÜHRUNG rail entry, not rail
    /// entries of their own; naming one opens FÜHRUNG and then that tab, the way a user gets there.
    /// </para>
    /// </remarks>
    public static TabControl SelectTab(Window window, string header)
    {
        var tabs = Tabs(window);
        for (var i = 0; i < tabs.ItemCount; i++)
        {
            if (HeaderOf(tabs, i) == header)
            {
                tabs.SelectedIndex = i;
                Dispatcher.UIThread.RunJobs();
                return tabs;
            }
        }

        if (FuehrungTabs.Contains(header))
        {
            SelectTab(window, "FÜHRUNG");
            var strip = LeadershipTabStrip(window);
            strip.SelectedItem = strip.Items.OfType<TabItem>().Single(t => Equals(t.Header, header));
            Dispatcher.UIThread.RunJobs();
            return tabs;
        }

        var shown = string.Join(
            ", ",
            Enumerable.Range(0, tabs.ItemCount)
                .Select(i => HeaderOf(tabs, i) ?? "?"));
        throw new InvalidOperationException(
            $"no rail tab headed \"{header}\" -- the rail shows: {shown}.");
    }

    /// <summary>
    /// Opens the rail entry headed <paramref name="railHeader"/>, then its own tab headed
    /// <paramref name="tabHeader"/>, the way a user gets there.
    /// </summary>
    public static TabControl SelectModuleTab(Window window, string railHeader, string tabHeader)
    {
        SelectTab(window, railHeader);
        var strip = ModuleTabStrip(window);
        strip.SelectedItem = strip.Items.OfType<TabItem>().Single(t => Equals(t.Header, tabHeader));
        Dispatcher.UIThread.RunJobs();
        return strip;
    }

    /// <summary>The <c>module-tabs</c> strip inside the open rail entry.</summary>
    public static TabControl ModuleTabStrip(Window window) =>
        SelectedTabContent(window).GetVisualDescendants().OfType<TabControl>()
            .Single(t => t.Classes.Contains("module-tabs"));

    private static readonly string[] FuehrungTabs = ["KRÄFTE", "FUNKTIONEN", "ORGANISATION", "LAGEKARTE"];

    /// <summary>The tab strip inside the FÜHRUNG rail entry; FÜHRUNG must be the open entry.</summary>
    public static TabControl LeadershipTabStrip(Window window) =>
        SelectedTabContent(window).GetVisualDescendants().OfType<TabControl>()
            .Single(t => t.Name == "LeadershipTabStrip");

    /// <summary>The realized visual of the selected tab's content.</summary>
    /// <remarks>
    /// <c>TabControl.SelectedContent</c> is the selected <em>item</em>, which is a Visual only
    /// while the tabs are literal TabItems carrying literal content. Taking the presenter's
    /// realized child instead keeps working once the rail is ItemsSource-driven and the items are
    /// view models.
    /// </remarks>
    public static Visual SelectedTabContent(Window window)
    {
        var host = Tabs(window).GetVisualDescendants().OfType<ContentPresenter>()
            .First(p => p.Name == "PART_SelectedContentHost");
        return host.Child
            ?? throw new InvalidOperationException("the selected rail tab has no realized content.");
    }

    /// <summary>
    /// The two status dots in a rail tab's header, in template order: complete, then incomplete.
    /// </summary>
    /// <remarks>
    /// They used to carry x:Names (AufbauCompleteDot and friends), which a templated header cannot
    /// have — one template now serves every tab. Scoping the search to the tab's own container is
    /// what replaces the name.
    /// </remarks>
    public static (Ellipse Complete, Ellipse Incomplete) RailStatusDots(Window window, string header)
    {
        var tabs = Tabs(window);
        for (var i = 0; i < tabs.ItemCount; i++)
        {
            var container = tabs.ContainerFromIndex(i);
            if (HeaderOf(tabs, i) != header)
            {
                continue;
            }

            var dots = container!.GetVisualDescendants().OfType<Ellipse>().ToArray();
            Assert.Equal(2, dots.Length);
            return (dots[0], dots[1]);
        }

        throw new InvalidOperationException($"no rail tab headed \"{header}\".");
    }

    /// <summary>Every rail tab's rendered header, in rail order.</summary>
    public static IReadOnlyList<string> RailHeaders(Window window)
    {
        var tabs = Tabs(window);
        return Enumerable.Range(0, tabs.ItemCount)
            .Select(i => HeaderOf(tabs, i) ?? "?")
            .ToArray();
    }

    /// <summary>
    /// A rail tab's header: the bound nav item's own label where there is one, otherwise whatever
    /// the container renders. See <see cref="SelectTab" /> for why this cannot read the visual.
    /// </summary>
    private static string? HeaderOf(TabControl tabs, int index) =>
        tabs.Items[index] switch
        {
            WorkspaceNavItemViewModel nav => nav.Header,
            _ => HeaderTextOf(tabs.ContainerFromIndex(index)),
        };

    private static string? HeaderTextOf(Control? container) =>
        container?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;
}

internal sealed class ManualTicker : ITicker
{
    private readonly List<Action> _subs = new();

    public IDisposable Subscribe(Action onTick)
    {
        _subs.Add(onTick);
        return new Sub();
    }

    public void Pulse()
    {
        foreach (var s in _subs.ToArray())
        {
            s();
        }
    }

    private sealed class Sub : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
