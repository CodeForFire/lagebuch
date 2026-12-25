using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Sync;

namespace LageBuch.Acceptance.Tests;

// The FÜHRUNG board: the A3 Führungs-sheet as a screen. Cards per node, the units on them, drag and
// drop between them on the desktop and the shared picker everywhere. Doubles as the PR screenshots.
public class LeadershipBoardRenderTests
{
    private const string IncidentPath = "/x.fwincident";

    private static LocalIncidentSession NewSession(FakeStore store, FixedClock clock) =>
        TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Huber", "Florian Emmering 12/1"),
            IncidentPath,
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());

    private static Guid AddNode(
        LocalIncidentSession session,
        CommandNodeKind kind,
        string name,
        Guid? parent = null,
        string? auftrag = null,
        Funkgruppen? funkgruppen = null,
        string? fuehrungsfahrzeug = null)
    {
        session.AddCommandNode(kind, name, parent, auftrag: auftrag, funkgruppen: funkgruppen, fuehrungsfahrzeug: fuehrungsfahrzeug);
        return session.Incident.CommandNodes[^1].Id;
    }

    private static Guid AddUnit(
        LocalIncidentSession session, string brigade, string callSign, int personnel, int scba, int officers, Guid? nodeId)
    {
        session.AddForceUnit(brigade, personnel, callSign, scbaCount: scba, officerCount: officers);
        var id = session.Incident.Forces[^1].Id;
        if (nodeId is not null)
        {
            session.MoveForceUnit(id, nodeId);
        }

        return id;
    }

    // The Funkgruppen a card lists under one kind, as shown.
    private static IEnumerable<string?> Lines(Control view, string name) =>
        view.GetVisualDescendants().OfType<ItemsControl>()
            .Where(i => i.Name == name && i.IsEffectivelyVisible)
            .SelectMany(i => i.GetVisualDescendants().OfType<SelectableTextBlock>())
            .Select(t => t.Text);

    // A Wohnhausbrand in Emmering as the sheet would carry it an hour in.
    private static void Fill(LocalIncidentSession session)
    {
        session.UpdateLeadershipPost(
            "Feuerwehrhaus Emmering", "Florian Emmering 1", "08141 40123", new Funkgruppen(["FW_EMMERING 1000"], ["307_F"]), "Florian Emmering 12/1");
        session.AssignRole("Einsatzleiter", "Max Mustermann", "Florian Emmering 1", slot: RoleSlot.Leiter);
        session.AssignRole("Melder", "Lukas Brandl", slot: RoleSlot.Melder);
        session.AssignRole("S2 Lage", "Erika Musterfrau", slot: RoleSlot.Fuehrungsassistent);

        var markt = AddNode(session, CommandNodeKind.Bereitstellung, "Bereitstellung Marktplatz", auftrag: "Nachrückende Kräfte sammeln");
        AddUnit(session, "FF Steinhöring", "Florian Steinhöring 40/1", 9, 4, 1, markt);

        var nord = AddNode(
            session,
            CommandNodeKind.Abschnitt,
            "Abschnitt 1 Nord",
            auftrag: "Brandbekämpfung Wohnhaus, Menschenrettung",
            funkgruppen: new Funkgruppen(["FW_EMMERING 1000"], ["301_F"]),
            fuehrungsfahrzeug: "Florian Aich 10/1");
        session.AssignRole("Abschnittsleiter", "Hans Huber", "Florian Aich 1", nodeId: nord, slot: RoleSlot.Leiter);
        session.AssignRole("Melder", "Lena Lehner", nodeId: nord, slot: RoleSlot.Melder);
        AddUnit(session, "FF Emmering", "Florian Emmering 40/1", 9, 4, 1, nord);
        AddUnit(session, "FF Aich", "Florian Aich 44/1", 9, 2, 1, nord);
        var dach = AddNode(
            session, CommandNodeKind.Unterabschnitt, "Dach", nord, auftrag: "Riegelstellung Dachstuhl", funkgruppen: new Funkgruppen(null, ["301_F"]));
        AddUnit(session, "FF Emmering", "Florian Emmering 30/1", 3, 0, 1, dach);

        var sued = AddNode(
            session, CommandNodeKind.Abschnitt, "Abschnitt 2 Süd", auftrag: "Schutz Nachbargebäude", funkgruppen: new Funkgruppen(["FW_EMMERING 1000"], ["307_F"]));
        session.AssignRole("Abschnittsleiter", "Josef Bauer", "Florian Aich 2", nodeId: sued, slot: RoleSlot.Leiter);
        AddUnit(session, "FF Aich", "Florian Aich 40/1", 9, 4, 1, sued);

        var rd = AddNode(session, CommandNodeKind.Partner, "Rettungsdienst", funkgruppen: new Funkgruppen(["RD_FFB 1001"], ["305_F"]));
        session.AssignRole("Einsatzleiter RD", "Sabine Schmid", "Rotkreuz Fürstenfeldbruck 1", nodeId: rd, slot: RoleSlot.Leiter);
        var polizei = AddNode(session, CommandNodeKind.Partner, "Polizei");
        session.AssignRole("Einsatzleiter Polizei", "Thomas Wagner", nodeId: polizei, slot: RoleSlot.Leiter);
        session.AssignRole("Fachberater THW", "Peter Maier", "Heros Fürstenfeldbruck 10/1", slot: RoleSlot.Fachberater);

        AddUnit(session, "FF Emmering", "Florian Emmering 11/2", 6, 0, 0, null);
        session.AssignRole("ZF", "Maria Musterfrau", section: "Wache Süd");
    }

    private sealed record Board(
        Window Window, LeadershipView View, LocalIncidentSession? Session, LeadershipViewModel Vm, IncidentWorkspaceViewModel Workspace);

    // What the FÜHRUNG tab gives a module in a 1400 px window: the rail takes 172 px.
    private const double WorkspaceHostWidth = 1228;

    private static Board Show(bool narrow = false, bool filled = true, double? width = null, Action<LocalIncidentSession>? more = null)
    {
        var clock = new FixedClock();
        var session = NewSession(new FakeStore(), clock);
        if (filled)
        {
            Fill(session);
        }

        more?.Invoke(session);
        return Host(session, clock, narrow, session, width);
    }

    private static Board ShowReadOnly()
    {
        var clock = new FixedClock();
        var store = new FakeStore();
        var seed = NewSession(store, clock);
        Fill(seed);
        seed.Close();
        return Host(LocalIncidentSession.OpenReadOnly(store, clock, IncidentPath), clock, narrow: false, null);
    }

    private static Board Host(IIncidentSession session, FixedClock clock, bool narrow, LocalIncidentSession? writable, double? width = null)
    {
        var workspace = new IncidentWorkspaceViewModel(
            session,
            clock,
            new NoopTicker(),
            WorkspaceRenderHelper.MasterData(),
            new FakeDialogs(),
            new NoopAlarmService(),
            new NoopIncidentHostController());
        workspace.Leadership.IsNarrow = narrow;
        var view = new LeadershipView { DataContext = workspace.Leadership };

        // The tab's own frame: the surface and padding the workspace draws round a module.
        var frame = new Border
        {
            Background = (Avalonia.Media.IBrush)Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "SurfaceBrush")!,
            Padding = new Thickness(narrow ? 12 : 24),
            Child = view,
        };
        var root = new Panel { Name = "WorkspaceRoot", Children = { frame } };
        root.Classes.Set("narrow", narrow);
        var window = new Window { Content = root, Width = width ?? (narrow ? 400 : 1400), Height = narrow ? 2900 : width is null ? 1500 : 2000 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new(window, view, writable, workspace.Leadership, workspace);
    }

    // A control inside a card template: its name is the template's, not the view's.
    // A press and release in the control's own top level: the window, or a flyout's popup.
    private static void Press(Control control)
    {
        var topLevel = TopLevel.GetTopLevel(control)!;
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), topLevel)!.Value;
        topLevel.MouseDown(centre, MouseButton.Left);
        topLevel.MouseUp(centre, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Visual root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<Border> Cards(Visual root) =>
        root.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("board-card") && b.DataContext is BoardNodeCard)
            .ToList();

    private static Border Card(Visual root, string name) =>
        Cards(root).Single(b => b.DataContext is BoardNodeCard { Name: var n } && n == name);

    // A control inside a card, as the pointer would hit it: its own name line.
    private static TextBlock NameOf(Border card) =>
        card.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "NodeCardName");

    private static Guid UnitId(Board board, string callSign) =>
        AllUnits(board.Vm).Single(u => u.CallSign == callSign).Id;

    private static IEnumerable<BoardUnitRow> AllUnits(LeadershipViewModel vm) =>
        vm.Sections.SelectMany(c => c.Units.Concat(c.Children.SelectMany(ch => ch.Units))).Concat(vm.UnplacedUnits);

    private static Guid? NodeOfUnit(LocalIncidentSession session, Guid unitId) =>
        session.Incident.Forces.Single(u => u.Id == unitId).NodeId;

    private static Guid NodeId(LocalIncidentSession session, string name) =>
        session.Incident.CommandNodes.Single(n => n.Name == name).Id;

    private static DataTransfer Dragging(Guid id)
    {
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(LeadershipView.UnitDragFormat, id.ToString()));
        return transfer;
    }

    private static DragEventArgs Over(DataTransfer transfer, Control target)
    {
        var over = new DragEventArgs(DragDrop.DragOverEvent, transfer, target, new Point(4, 4), KeyModifiers.None);
        target.RaiseEvent(over);
        Dispatcher.UIThread.RunJobs();
        return over;
    }

    // A drag over the board at a point given in the scroller's own coordinates.
    private static void OverIn(DataTransfer transfer, Board board, ScrollViewer scroller, Point point)
    {
        var root = board.View.GetControl<StackPanel>("BoardRoot");
        var at = scroller.TranslatePoint(point, root)!.Value;
        root.RaiseEvent(new DragEventArgs(DragDrop.DragOverEvent, transfer, root, at, KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();
    }

    // #826: a small screen, so the board and its chart both run past the visible area.
    private static Board ShowSmall()
    {
        var board = Show(width: 1024, more: s =>
        {
            foreach (var n in new[] { "Abschnitt 3 West", "Abschnitt 4 Ost", "Abschnitt 5 Rückseite" })
            {
                s.AddCommandNode(CommandNodeKind.Abschnitt, n);
            }
        });
        board.Window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        return board;
    }

    private static void Drop(DataTransfer transfer, Control target)
    {
        target.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, transfer, target, new Point(4, 4), KeyModifiers.None));
        Dispatcher.UIThread.RunJobs();
    }

    // #836: nothing on the board could be copied, not even a Funkrufname or a Standort. Every value
    // on a card is selectable now; the labels beside them are not.
    [AvaloniaFact]
    public async Task The_board_s_values_can_be_selected_and_copied()
    {
        var board = Show();
        var values = board.View.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("field-value") || t.Classes.Contains("card-name") || t.Classes.Contains("unit-title"))
            .ToList();
        Assert.NotEmpty(values);
        Assert.All(values, t => Assert.IsType<SelectableTextBlock>(t));
        Assert.DoesNotContain(
            board.View.GetVisualDescendants().OfType<SelectableTextBlock>(),
            t => t.Classes.Contains("field-label"));

        var leiter = Assert.IsType<SelectableTextBlock>(Named<TextBlock>(board.View, "ElLeiterText"));
        await board.Window.Clipboard!.SetTextAsync("vorher");
        leiter.Focus();
        leiter.SelectAll();
        board.Window.Press(PhysicalKey.C, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Max Mustermann · Florian Emmering 1", await board.Window.Clipboard!.TryGetTextAsync());
    }

    // #825: a unit set to Bereitstellungsraum but placed nowhere stands in every Bereitstellungsraum,
    // marked, and leaves the Nicht-zugeordnet strip.
    [AvaloniaFact]
    public void A_unit_waiting_by_status_is_marked_in_every_Bereitstellungsraum()
    {
        var board = Show(more: s =>
        {
            AddNode(s, CommandNodeKind.Bereitstellung, "Bereitstellung Gewerbegebiet");
            s.AddForceUnit("FF Puch", 9, "Florian Puch 40/1", status: "Bereitstellungsraum", scbaCount: 4, officerCount: 1);
        });
        Capture(board.Window, "leadership-bereitstellung-wartend.png");

        foreach (var name in new[] { "Bereitstellung Marktplatz", "Bereitstellung Gewerbegebiet" })
        {
            var hints = Card(board.View, name).GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name == "UnitWaitingHint" && t.IsEffectivelyVisible)
                .ToList();
            Assert.Equal(BoardUnitRow.WaitingText, Assert.Single(hints).Text);
        }

        Assert.DoesNotContain(
            board.View.GetControl<ItemsControl>("UnplacedUnits").GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text == "Florian Puch 40/1");
    }

    // A value turned selectable keeps the look its TextBlock had: the theme's TextBlock styles name
    // their type, and a type selector does not match a subclass.
    [AvaloniaFact]
    public void A_selectable_value_keeps_the_body_font_and_size()
    {
        var board = Show();

        var leiter = Named<TextBlock>(board.View, "ElLeiterText");

        Assert.Equal(Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "BodyFont"), leiter.FontFamily);
        Assert.Equal(14, leiter.FontSize, precision: 0);
        Assert.Equal(TextWrapping.Wrap, leiter.TextWrapping);
    }

    // #878: each Funkgruppe on a card carries its mark against the level above, named for a screen
    // reader; a line whose kind is not checked carries none.
    [AvaloniaFact]
    public void Each_funkgruppe_mark_on_a_card_is_named_for_automation()
    {
        var board = Show();

        var marks = board.View.GetVisualDescendants().OfType<PathIcon>()
            .Where(p => p.IsEffectivelyVisible && AutomationProperties.GetName(p) is { Length: > 0 })
            .Select(AutomationProperties.GetName)
            .ToList();

        // Nord: TMO shared, DMO not. Dach: DMO shared with Nord. Süd: both shared. RD: neither, so
        // the Einsatzleitung, which Polizei shares nothing with either, marks neither of its own.
        Assert.Equal(4, marks.Count(m => m == "gemeinsame Funkgruppe"));
        Assert.Equal(5, marks.Count(m => m == "keine gemeinsame Funkgruppe"));
    }

    // A Funkgruppe with its Kurzwahl reads as one line on a card, not "FW_FFB (KW:" over "2062)":
    // the rows used to share the card's width with AUFLÖSEN.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_funkgruppe_with_its_kurzwahl_stays_on_one_line_on_a_card(bool narrow)
    {
        var board = Show(narrow: narrow, more: s => AddNode(
            s,
            CommandNodeKind.Abschnitt,
            "Ost",
            auftrag: "Brandbekämpfung Ostflanke",
            funkgruppen: new Funkgruppen(["FW_FFB (KW: 2062)", "BR_DAH (KW: 2054)"], ["307_F* (KW: 307)", "310_F* (KW: 310)"])));

        var lines = board.View.GetVisualDescendants().OfType<ItemsControl>()
            .Where(i => i.Name is "NodeTmo" or "NodeDmo" && i.IsEffectivelyVisible)
            .SelectMany(i => i.GetVisualDescendants().OfType<SelectableTextBlock>())
            .Where(t => t.Text?.Contains("(KW:", StringComparison.Ordinal) == true)
            .ToList();

        Assert.Equal(4, lines.Count);
        Assert.All(lines, t => Assert.True(t.TextLayout.TextLines.Count == 1, $"'{t.Text}' wraps over {t.TextLayout.TextLines.Count} lines"));
    }

    // #887: a second TMO Funkgruppe beside one the Einsatzleitung shares is no warning.
    [AvaloniaFact]
    public void A_second_funkgruppe_beside_a_shared_one_carries_no_warning()
    {
        var board = Show(more: s => AddNode(
            s, CommandNodeKind.Abschnitt, "Abschnitt 3 West", funkgruppen: new Funkgruppen(["FW_EMMERING 1000", "FW_WEST 1010"], ["307_F"])));
        Capture(board.Window, "fuehrung-funkgruppe-second-tmo.png");
        var west = Card(board.View, "Abschnitt 3 West");

        // Each TMO line with the mark it shows, so a mark on the wrong line cannot pass.
        var tmo = west.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "NodeTmo")
            .GetVisualDescendants().OfType<Grid>()
            .Select(line => (
                Text: line.GetVisualDescendants().OfType<SelectableTextBlock>().Single().Text,
                Mark: line.GetVisualChildren().OfType<PathIcon>().Where(p => p.IsEffectivelyVisible).Select(AutomationProperties.GetName).SingleOrDefault()))
            .ToList();

        Assert.Equal<(string?, string?)>([("FW_EMMERING 1000", "gemeinsame Funkgruppe"), ("FW_WEST 1010", null)], tmo);
        Assert.DoesNotContain(
            west.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "NodeFunkHint" && t.IsEffectivelyVisible);
    }

    // Each Funkgruppe line of one kind with the mark it shows, so a mark on the wrong line cannot pass.
    private static List<(string? Text, string? Mark)> Marks(Visual root, string name) =>
        root.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == name)
            .GetVisualDescendants().OfType<Grid>()
            .Select(line => (
                line.GetVisualDescendants().OfType<SelectableTextBlock>().Single().Text,
                line.GetVisualChildren().OfType<PathIcon>().Where(p => p.IsEffectivelyVisible).Select(AutomationProperties.GetName).SingleOrDefault()))
            .ToList();

    private static List<string?> FunkHints(Visual root, string name) =>
        [.. root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == name && t.IsEffectivelyVisible).Select(t => t.Text)];

    // The v0.10.0-beta.1 report, literally: EL Fw on TMO A, EL RD on TMO B, no DMO on either side.
    // Both cards say it, and both mark their TMO line.
    [AvaloniaFact]
    public void A_partner_on_another_tmo_without_any_dmo_is_flagged_on_both_einsatzleitungen()
    {
        var board = Show(filled: false, more: s =>
        {
            s.UpdateLeadershipPost("Feuerwehrhaus Emmering", "Florian Emmering 1", null, new Funkgruppen(["FW_EMMERING 1000"], null));
            AddNode(s, CommandNodeKind.Partner, "Rettungsdienst", funkgruppen: new Funkgruppen(["RD_FFB 1001"], null));
        });
        Capture(board.Window, "fuehrung-funkcheck-partner-mismatch.png");
        var rd = Card(board.View, "Rettungsdienst");

        Assert.Equal(["Keine gemeinsame TMO-Funkgruppe mit Einsatzleitung"], FunkHints(rd, "NodeFunkHint"));
        Assert.Equal<(string?, string?)>([("RD_FFB 1001", "keine gemeinsame Funkgruppe")], Marks(rd, "NodeTmo"));
        Assert.Equal(["Keine gemeinsame TMO-Funkgruppe mit Einsatzleitung Rettungsdienst"], FunkHints(board.View, "ElFunkHint"));
        Assert.Equal<(string?, string?)>([("FW_EMMERING 1000", "keine gemeinsame Funkgruppe")], Marks(board.View, "ElTmo"));
    }

    // A TMO the Einsatzleitung shares with one partner is checked on both cards; the partner it
    // shares none with is named on the Einsatzleitung's card.
    [AvaloniaFact]
    public void A_tmo_shared_with_a_partner_is_checked_on_both_einsatzleitungen()
    {
        var board = Show(filled: false, more: s =>
        {
            s.UpdateLeadershipPost("Feuerwehrhaus Emmering", "Florian Emmering 1", null, new Funkgruppen(["FW_EMMERING 1000"], ["307_F"]));
            AddNode(s, CommandNodeKind.Partner, "Rettungsdienst", funkgruppen: new Funkgruppen(["FW_EMMERING 1000"], ["307_F"]));
            AddNode(s, CommandNodeKind.Partner, "Polizei", funkgruppen: new Funkgruppen(["POL_FFB 1"], ["307_F"]));
        });
        Capture(board.Window, "fuehrung-funkcheck-partner-shared.png");
        var rd = Card(board.View, "Rettungsdienst");

        Assert.Equal<(string?, string?)>([("FW_EMMERING 1000", "gemeinsame Funkgruppe")], Marks(rd, "NodeTmo"));
        Assert.Equal<(string?, string?)>([("307_F", "gemeinsame Funkgruppe")], Marks(rd, "NodeDmo"));
        Assert.Empty(FunkHints(rd, "NodeFunkHint"));
        Assert.Equal<(string?, string?)>([("FW_EMMERING 1000", "gemeinsame Funkgruppe")], Marks(board.View, "ElTmo"));
        Assert.Equal<(string?, string?)>([("307_F", "gemeinsame Funkgruppe")], Marks(board.View, "ElDmo"));
        Assert.Equal(["Keine gemeinsame TMO-Funkgruppe mit Einsatzleitung Polizei"], FunkHints(board.View, "ElFunkHint"));
    }

    [AvaloniaFact]
    public void The_board_draws_every_part_of_the_sheet()
    {
        var board = Show();
        var view = board.View;

        Assert.Equal("ILS", view.GetControl<TextBlock>("DispatchCentreText").Text);
        Assert.Equal("Max Mustermann · Florian Emmering 1", Named<TextBlock>(view, "ElLeiterText").Text);
        Assert.Equal("Lukas Brandl", Named<TextBlock>(view, "ElMelderText").Text);
        Assert.Equal(["FW_EMMERING 1000"], Lines(view, "ElTmo"));
        Assert.Equal(["307_F"], Lines(view, "ElDmo"));
        Assert.Equal("Florian Emmering 12/1", Named<TextBlock>(view, "ElFahrzeug").Text);
        Assert.Equal(
            ["Florian Aich 10/1"],
            view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "NodeFahrzeug" && t.IsEffectivelyVisible).Select(t => t.Text));
        Assert.Equal(
            ["FW_EMMERING 1000", "FW_EMMERING 1000", "RD_FFB 1001"],
            Lines(view, "NodeTmo").Order(StringComparer.Ordinal));

        // Nord misses the DMO; the Bereitstellung, RD and Polizei both kinds; Dach has no TMO.
        Assert.Equal(
            [
                "Keine gemeinsame DMO-Funkgruppe mit Einsatzleitung",
                "Keine gemeinsame TMO- und DMO-Funkgruppe mit Einsatzleitung",
                "Keine gemeinsame TMO- und DMO-Funkgruppe mit Einsatzleitung",
                "Keine gemeinsame TMO- und DMO-Funkgruppe mit Einsatzleitung",
                "Keine gemeinsame TMO-Funkgruppe mit Abschnitt Abschnitt 1 Nord",
            ],
            view.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name == "NodeFunkHint" && t.IsEffectivelyVisible).Select(t => t.Text).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["Keine gemeinsame TMO- und DMO-Funkgruppe mit Einsatzleitung Rettungsdienst und Polizei"],
            FunkHints(view, "ElFunkHint"));
        Assert.False(Named<Grid>(view, "ElFurther").IsVisible);

        // On the desktop the reason AUFLÖSEN is off is the button's tooltip, not a line on the card.
        Assert.All(
            view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "DissolveBlockedText"),
            t => Assert.False(t.IsVisible));

        // The sections stand in one row of equal width below the Einsatzleitung, as on the sheet; the
        // Unterabschnitt hangs below its Abschnitt as a card of its own, not inside it.
        var chart = view.GetControl<StackPanel>("OrgChart");
        double TopOf(Border b) => b.TranslatePoint(default, chart)!.Value.Y;
        var sections = Cards(view.GetControl<ItemsControl>("SectionCards"))
            .Where(b => b.DataContext is BoardNodeCard { IsUnterabschnitt: false })
            .ToList();
        Assert.Equal(
            ["Bereitstellung Marktplatz", "Abschnitt 1 Nord", "Abschnitt 2 Süd"],
            sections.Select(b => ((BoardNodeCard)b.DataContext!).Name));
        Assert.All(sections, s => Assert.True(Math.Abs(s.Bounds.Width - 320) <= 0.5, $"width {s.Bounds.Width}"));
        Assert.All(sections, s => Assert.True(Math.Abs(TopOf(s) - TopOf(sections[0])) <= 0.5));
        var el = Named<Border>(view, "ElCard");
        Assert.True(TopOf(sections[0]) > TopOf(el) + el.Bounds.Height);
        var nordCard = Card(view, "Abschnitt 1 Nord");
        var dach = Card(view, "Dach");
        Assert.DoesNotContain(dach.GetVisualAncestors(), a => ReferenceEquals(a, nordCard));
        Assert.True(TopOf(dach) > TopOf(nordCard) + nordCard.Bounds.Height);
        Assert.Contains("unterabschnitt", dach.Classes);

        // The partner Einsatzleitungen and the Fachberater beside the Einsatzleitung.
        Assert.Equal(
            ["Rettungsdienst", "Polizei"],
            Cards(view.GetControl<ItemsControl>("TopRowCards")).Select(b => ((BoardNodeCard)b.DataContext!).Name));
        Assert.True(Named<Border>(view, "FachberaterCard").IsVisible);
        Assert.True(view.GetControl<Border>("UnplacedStrip").IsVisible);
        Assert.Contains(
            "Florian Emmering 11/2",
            view.GetControl<ItemsControl>("UnplacedUnits").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains(
            "Abschnitt (Freitext): Wache Süd",
            view.GetControl<ItemsControl>("FreeTextSectionCards").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

        // Only an Abschnitt offers an Unterabschnitt.
        static bool OffersUnterabschnitt(Border card) => card.GetVisualDescendants().OfType<Button>()
            .Any(b => Equals(b.Content, "+ UNTERABSCHNITT") && b.IsEffectivelyVisible
                && ReferenceEquals(b.GetVisualAncestors().OfType<Border>().First(a => a.Classes.Contains("board-card")), card));
        Assert.True(OffersUnterabschnitt(Card(view, "Abschnitt 1 Nord")));
        Assert.False(OffersUnterabschnitt(Card(view, "Bereitstellung Marktplatz")));
        Assert.False(OffersUnterabschnitt(Card(view, "Polizei")));

        Capture(board.Window, "fuehrung-board.png");
    }

    // Feedback from an Übung: a Führungsunterstützung could be added on the board and then neither
    // corrected nor handed over there.
    [AvaloniaFact]
    public void A_fuehrungsunterstuetzung_is_corrected_and_handed_over_on_the_einsatzleitung()
    {
        var board = Show();
        var el = Named<Border>(board.View, "ElCard");
        Assert.Contains(
            "FÜHRUNGSUNTERSTÜTZUNG", el.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal("+ HINZUFÜGEN", Named<Button>(el, "AddAssistantButton").Content);

        // Under the name, inside the card: a long Funktion and name must not push the card wider.
        var edit = Named<Button>(el, "EditAssistantButton");
        var right = edit.TranslatePoint(new Point(edit.Bounds.Width, 0), el)!.Value.X;
        Assert.True(right <= el.Bounds.Width, $"ÄNDERN ends at {right}, card is {el.Bounds.Width}");
        Assert.Equal("S2 Lage (Erika Musterfrau) ändern", AutomationProperties.GetName(edit));

        Press(edit);
        var dialog = Assert.IsType<RoleAssignmentDialogViewModel>(board.Workspace.PendingRoleAssignmentDialog);
        Assert.Equal(RoleAssignmentDialogMode.Edit, dialog.Mode);
        dialog.PersonName = "Erika Musterfrau-Huber";
        dialog.SaveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(board.Workspace.PendingRoleAssignmentDialog);
        Assert.Contains(
            "Erika Musterfrau-Huber",
            Named<ItemsControl>(el, "ElAssistantRows").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

        Press(Named<Button>(el, "TransferAssistantButton"));
        var handover = Assert.IsType<RoleAssignmentDialogViewModel>(board.Workspace.PendingRoleAssignmentDialog);
        Assert.Equal(RoleAssignmentDialogMode.Transfer, handover.Mode);
        handover.PersonName = "Lena Lehner";
        handover.SaveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var s2 = board.Session!.Incident.Roles.Where(r => r.Role == "S2 Lage").ToList();
        Assert.Equal(2, s2.Count);
        Assert.Equal("Lena Lehner", s2.Single(r => r.To is null).PersonName);
        Assert.Equal(RoleSlot.Fuehrungsassistent, s2.Single(r => r.To is null).Slot);
    }

    // The sheet's top row: the Einsatzleitung with its peers beside it, one dashed line between each.
    // Wider than the workspace, the chart scrolls sideways on its own; the board below keeps its width.
    [AvaloniaFact]
    public void The_top_row_stays_one_row_of_peers_and_the_chart_scrolls_sideways()
    {
        var board = Show(width: WorkspaceHostWidth, more: s =>
        {
            s.AddCommandNode(CommandNodeKind.Partner, "THW", funkgruppen: new Funkgruppen(["THW_FFB 1002"], null));
            s.AddCommandNode(CommandNodeKind.Partner, "Wasserwacht");
        });
        var chart = board.View.GetControl<StackPanel>("OrgChart");
        var row = board.View.GetControl<ItemsControl>("TopRowCards");
        var el = Named<Border>(board.View, "ElCard");
        var partners = Cards(row);
        Assert.Equal(["Rettungsdienst", "Polizei", "THW", "Wasserwacht"], partners.Select(b => ((BoardNodeCard)b.DataContext!).Name));
        var cards = new List<Border> { el };
        cards.AddRange(partners);
        cards.Add(Named<Border>(board.View, "FachberaterCard"));

        double Top(Border b) => b.TranslatePoint(default, chart)!.Value.Y;
        Assert.All(cards, c => Assert.True(Math.Abs(Top(c) - Top(el)) <= 0.5, $"top {Top(c)} vs {Top(el)}"));
        Assert.All(cards, c => Assert.True(Math.Abs(c.Bounds.Width - 320) <= 0.5, $"width {c.Bounds.Width}"));

        var peers = row.GetVisualDescendants().OfType<OrgPeersPanel>().Single();
        Assert.Equal(cards.Count - 1, peers.Connectors.Count);
        var scroll = board.View.GetControl<ScrollViewer>("ChartScroll");
        Assert.True(scroll.Extent.Width > scroll.Viewport.Width + 1, $"extent {scroll.Extent.Width}, viewport {scroll.Viewport.Width}");
        var strip = board.View.GetControl<Border>("UnplacedStrip");
        Assert.True(strip.Bounds.Width <= WorkspaceHostWidth, $"Nicht zugeordnet is {strip.Bounds.Width} wide");
        Capture(board.Window, "fuehrung-board-workspace.png");
    }

    [AvaloniaFact]
    public void A_unit_title_is_never_trimmed_in_a_card_or_an_unterabschnitt()
    {
        var board = Show(more: s => s.AddForceUnit(
            "FF Fürstenfeldbruck", 9, "Florian Fürstenfeldbruck 40/1", scbaCount: 4, officerCount: 1));
        var id = board.Session!.Incident.Forces[^1].Id;
        board.Session.MoveForceUnit(id, NodeId(board.Session, "Dach"));
        Dispatcher.UIThread.RunJobs();

        var titles = board.View.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "UnitTitle").ToList();
        Assert.Contains(titles, t => t.Text == "Florian Fürstenfeldbruck 40/1");
        Assert.All(titles, t =>
        {
            Assert.Equal(Avalonia.Media.TextTrimming.None, t.TextTrimming);
            Assert.True(t.TextLayout.TextLines.Count == 1, $"{t.Text} breaks over {t.TextLayout.TextLines.Count} lines");
            Assert.Equal(t.Text, ToolTip.GetTip(t));
        });
    }

    // The Funkrufname already names the Wache ("FFB 1/40/1" over "FFB Wache 1"), so the board
    // does not repeat it under the unit.
    [AvaloniaFact]
    public void A_unit_with_a_funkrufname_does_not_repeat_its_wache_on_the_board()
    {
        var board = Show();

        var texts = board.View.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.DataContext is BoardUnitRow && t.IsEffectivelyVisible)
            .Select(t => t.Text)
            .ToList();
        Assert.Contains("Florian Emmering 40/1", texts);
        Assert.DoesNotContain("FF Emmering", texts);
        Assert.DoesNotContain("FF Aich", texts);
    }

    [AvaloniaFact]
    public void The_units_table_lines_its_columns_up_across_rows()
    {
        var board = Show();
        var nord = Card(board.View, "Abschnitt 1 Nord");

        // The Abschnitt's own rows, not its Unterabschnitt's: each card is its own table.
        var strengths = nord.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.DataContext is BoardUnitRow && t.Text is "0/1/8/9"
                && ReferenceEquals(t.GetVisualAncestors().OfType<Border>().First(a => a.Classes.Contains("board-card")), nord))
            .ToList();
        Assert.Equal(2, strengths.Count);
        var lefts = strengths.Select(t => t.TranslatePoint(default, nord)!.Value.X).ToList();
        Assert.True(Math.Abs(lefts[0] - lefts[1]) <= 0.5, $"{lefts[0]} vs {lefts[1]}");
    }

    [AvaloniaFact]
    public void The_narrow_board_is_one_full_width_column_without_grips()
    {
        var board = Show(narrow: true);
        var view = board.View;
        var root = view.GetControl<StackPanel>("BoardRoot");
        var width = root.Bounds.Width;

        // One column, an indented tree: every card ends at the right edge, each level starts further in.
        double LeftOf(Border b) => b.TranslatePoint(default, root)!.Value.X;
        foreach (var card in Cards(view).Where(c => c.DataContext is BoardNodeCard { Kind: not CommandNodeKind.Partner }))
        {
            var right = LeftOf(card) + card.Bounds.Width;
            Assert.True(Math.Abs(right - width) <= 1, $"{((BoardNodeCard)card.DataContext!).Name} ends at {right} of {width}");
        }

        Assert.True(LeftOf(Card(view, "Abschnitt 1 Nord")) > LeftOf(Named<Border>(view, "ElCard")) + 10);
        Assert.True(LeftOf(Card(view, "Dach")) > LeftOf(Card(view, "Abschnitt 1 Nord")) + 10);
        Assert.Empty(view.GetVisualDescendants().OfType<OrgPeersPanel>().Single().Connectors);
        Assert.Contains(view.GetVisualDescendants().OfType<OrgChildrenPanel>(), p => p.IsCompact && p.Segments.Count > 0);
        Assert.True(Math.Abs(Named<Border>(view, "ElCard").Bounds.Width - width) <= 1);
        Assert.True(Math.Abs(Named<Border>(view, "FachberaterCard").Bounds.Width - width) <= 1);
        var grips = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("unit-grip")).ToList();
        Assert.NotEmpty(grips);
        Assert.All(grips, g => Assert.False(g.IsVisible));
        Assert.All(
            view.GetVisualDescendants().OfType<NodeChoicePicker>().ToList(),
            p => Assert.True(p.IsEffectivelyVisible && p.IsEffectivelyEnabled));

        // The phone's only way to move a unit stays a thumb target, icon or not.
        var touch = (double)Application.Current!.FindResource(Application.Current!.ActualThemeVariant, "ControlHeightTouch")!;
        Assert.All(
            view.GetVisualDescendants().OfType<NodeChoicePicker>().Select(p => p.GetControl<Button>("PickerButton")).ToList(),
            b => Assert.True(b.Bounds.Width >= touch - 1 && b.Bounds.Height >= touch - 1, $"{b.Bounds.Size} below {touch}"));

        // A phone has no hover: the reason AUFLÖSEN is off stands on the card, only where it is off.
        TextBlock Reason(string name) => Card(view, name).GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Name == "DissolveBlockedText");
        Assert.True(Reason("Abschnitt 2 Süd").IsVisible);
        Assert.Equal("Erst die Einheiten verschieben.", Reason("Abschnitt 2 Süd").Text);
        Capture(board.Window, "fuehrung-board-narrow.png");
    }

    [AvaloniaFact]
    public void The_narrow_board_shows_no_reason_on_a_card_that_can_be_dissolved()
    {
        var board = Show(narrow: true, filled: false, more: s => s.AddCommandNode(CommandNodeKind.Abschnitt, "Abschnitt 1"));

        var reason = Card(board.View, "Abschnitt 1").GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Name == "DissolveBlockedText");
        Assert.False(reason.IsVisible);
    }

    [AvaloniaFact]
    public void A_further_leiter_typed_on_funktionen_stands_under_weitere_on_the_einsatzleitung()
    {
        var board = Show(more: s => s.AssignRole("Einsatzabschnittsleiter", "Georg Lechner", slot: RoleSlot.Leiter));

        var further = Named<Grid>(board.View, "ElFurther");
        Assert.True(further.IsVisible);
        Assert.Contains("Georg Lechner", further.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal("Max Mustermann · Florian Emmering 1", Named<TextBlock>(board.View, "ElLeiterText").Text);
    }

    // #824: an EAL typed on FUNKTIONEN with an Abschnitt stands on a Freitext card at the foot of the
    // board; one press forms that Abschnitt and the EAL leads it.
    private static void FreitextEal(LocalIncidentSession s)
    {
        s.AssignRole("Einsatzleiter", "Max Mustermann", "Florian Emmering 1", slot: RoleSlot.Leiter);
        var nord = AddNode(s, CommandNodeKind.Abschnitt, "Abschnitt 1 Nord", auftrag: "Brandbekämpfung Wohnhaus");
        s.AssignRole("EAL", "Hans Huber", "Florian Aich 1", nodeId: nord, slot: RoleSlot.Leiter);
        s.AssignRole("EAL", "Georg Lechner", "Florian Emmering 40/1", section: "Abschnitt 2 Süd", slot: RoleSlot.Leiter);
        s.AssignRole("Melder", "Anna Brandl", section: "Abschnitt 2 Süd", slot: RoleSlot.Melder);
    }

    [AvaloniaFact]
    public void A_freitext_abschnitt_is_taken_into_the_structure_from_its_card()
    {
        var board = Show(filled: false, more: FreitextEal);
        var view = board.View;

        var cards = view.GetControl<ItemsControl>("FreeTextSectionCards");
        Assert.True(cards.IsVisible);
        var adopt = cards.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AdoptFreeTextSectionButton");
        Assert.True(adopt.IsEffectivelyEnabled);
        Assert.Equal("Abschnitt Abschnitt 2 Süd übernehmen", AutomationProperties.GetName(adopt));
        Assert.Equal(2, cards.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "EditAssistantButton"));
        Capture(board.Window, "fuehrung-freitext-before-adopt.png");

        Press(adopt);
        Dispatcher.UIThread.RunJobs();

        Assert.False(cards.IsVisible);
        var sued = board.Vm.Sections.Single(c => c.Name == "Abschnitt 2 Süd");
        Assert.Equal("Georg Lechner", sued.Leiter?.PersonName);
        Assert.Equal("Anna Brandl", sued.Melder?.PersonName);
        Capture(board.Window, "fuehrung-freitext-after-adopt.png");
    }

    [AvaloniaFact]
    public void A_new_incident_shows_only_the_einsatzleitung_and_the_add_buttons()
    {
        var board = Show(filled: false);
        var view = board.View;

        Assert.Empty(Cards(view));
        Assert.True(Named<Border>(view, "ElCard").IsEffectivelyVisible);
        Assert.Equal("—", Named<TextBlock>(view, "ElLeiterText").Text);
        Assert.False(view.GetControl<ItemsControl>("SectionCards").IsVisible);
        Assert.False(view.GetControl<Border>("UnplacedStrip").IsVisible);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(), b => b.Name == "FachberaterCard");
        Assert.False(view.GetControl<ItemsControl>("FreeTextSectionCards").IsVisible);
        Assert.True(view.GetControl<Button>("LeadershipAddAbschnittButton").IsEffectivelyEnabled);
        Assert.True(view.GetControl<Button>("AddRettungsdienstButton").IsEffectivelyEnabled);
        Capture(board.Window, "fuehrung-board-empty.png");
    }

    [AvaloniaFact]
    public void Dropping_a_unit_on_a_card_moves_it_there()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Steinhöring 40/1");
        var sued = Card(board.View, "Abschnitt 2 Süd");
        var target = NameOf(sued);
        using var transfer = Dragging(unit);
        board.Vm.BeginDrag(unit);
        Dispatcher.UIThread.RunJobs();

        var over = Over(transfer, target);

        Assert.Equal(DragDropEffects.Move, over.DragEffects);
        Assert.Contains("drop-target", sued.Classes);
        Capture(board.Window, "fuehrung-board-drag.png");

        Drop(transfer, target);
        board.Vm.EndDrag();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(NodeId(session, "Abschnitt 2 Süd"), NodeOfUnit(session, unit));
        Assert.DoesNotContain(board.View.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("drop-target"));
        Assert.Contains(board.Vm.Sections.Single(c => c.Name == "Abschnitt 2 Süd").Units, u => u.Id == unit);
    }

    [AvaloniaFact]
    public void Dragging_a_unit_near_the_bottom_edge_scrolls_the_board_down()
    {
        var board = ShowSmall();
        var scroll = board.View.GetControl<ScrollViewer>("BoardScroll");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 1, $"extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}");
        using var transfer = Dragging(UnitId(board, "Florian Steinhöring 40/1"));
        Capture(board.Window, "fuehrung-board-autoscroll-before.png");

        OverIn(transfer, board, scroll, new Point(200, scroll.Viewport.Height - 4));

        Assert.True(scroll.Offset.Y > 1, $"offset {scroll.Offset.Y}");
        Capture(board.Window, "fuehrung-board-autoscroll.png");
        var down = scroll.Offset.Y;
        OverIn(transfer, board, scroll, new Point(200, 4));
        Assert.True(scroll.Offset.Y < down, $"offset {scroll.Offset.Y} after {down}");
        Drop(transfer, board.View.GetControl<StackPanel>("BoardRoot"));
    }

    [AvaloniaFact]
    public void Dragging_a_unit_near_the_right_edge_of_the_chart_scrolls_it_sideways()
    {
        var board = ShowSmall();
        var chart = board.View.GetControl<ScrollViewer>("ChartScroll");
        Assert.True(chart.Extent.Width > chart.Viewport.Width + 1, $"extent {chart.Extent.Width}, viewport {chart.Viewport.Width}");
        using var transfer = Dragging(UnitId(board, "Florian Steinhöring 40/1"));

        OverIn(transfer, board, chart, new Point(chart.Viewport.Width - 4, 40));

        Assert.True(chart.Offset.X > 1, $"offset {chart.Offset.X}");
        Drop(transfer, board.View.GetControl<StackPanel>("BoardRoot"));
    }

    [AvaloniaFact]
    public void Dragging_away_from_the_edges_does_not_scroll()
    {
        var board = ShowSmall();
        var scroll = board.View.GetControl<ScrollViewer>("BoardScroll");
        var chart = board.View.GetControl<ScrollViewer>("ChartScroll");
        using var transfer = Dragging(UnitId(board, "Florian Steinhöring 40/1"));

        OverIn(transfer, board, scroll, new Point(scroll.Viewport.Width / 2, scroll.Viewport.Height / 2));

        Assert.True(scroll.Offset.Y < 0.5, $"offset {scroll.Offset.Y}");
        Assert.True(chart.Offset.X < 0.5, $"offset {chart.Offset.X}");
        Drop(transfer, board.View.GetControl<StackPanel>("BoardRoot"));
    }

    [AvaloniaFact]
    public void A_drop_on_an_unterabschnitt_goes_to_the_unterabschnitt_not_its_abschnitt()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Aich 40/1");
        var dach = Card(board.View, "Dach");
        using var transfer = Dragging(unit);

        var over = Over(transfer, NameOf(dach));
        Assert.Equal(DragDropEffects.Move, over.DragEffects);
        Assert.Contains("drop-target", dach.Classes);
        Assert.DoesNotContain("drop-target", Card(board.View, "Abschnitt 1 Nord").Classes);
        Drop(transfer, NameOf(dach));

        Assert.Equal(NodeId(session, "Dach"), NodeOfUnit(session, unit));
    }

    [AvaloniaFact]
    public void A_drop_on_the_strip_takes_the_unit_out_of_its_abschnitt()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Emmering 40/1");
        var strip = board.View.GetControl<Border>("UnplacedStrip");
        using var transfer = Dragging(unit);

        var over = Over(transfer, strip);
        Assert.Equal(DragDropEffects.Move, over.DragEffects);
        Assert.Contains("drop-target", strip.Classes);
        Drop(transfer, strip);

        Assert.Null(NodeOfUnit(session, unit));
        Assert.Contains(board.Vm.UnplacedUnits, u => u.Id == unit);
    }

    // #888: a Fahrzeug from the Nicht-zugeordnet strip dropped on the Einsatzleitung becomes its
    // Führungsfahrzeug, as the dialog makes it, and stays where it was.
    [AvaloniaFact]
    public void Dropping_a_unit_on_the_einsatzleitung_makes_it_the_fuehrungsfahrzeug()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Emmering 11/2");
        var el = board.View.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ElCard");
        var target = Named<TextBlock>(board.View, "ElFahrzeug");
        var hint = Named<TextBlock>(board.View, "ElDropHint");
        var height = el.Bounds.Height;
        using var transfer = Dragging(unit);
        board.Vm.BeginDrag(unit);
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(hint.Text), "the hint says nothing until the unit is over the card");

        var over = Over(transfer, target);
        Capture(board.Window, "fuehrung-el-drag.png");

        Assert.Equal(DragDropEffects.Move, over.DragEffects);
        Assert.Contains("drop-target", el.Classes);
        Assert.Equal("WIRD FÜHRUNGSFAHRZEUG", hint.Text);
        Assert.True(Math.Abs(el.Bounds.Height - height) <= 0.5, $"card height {el.Bounds.Height}, was {height}");

        Drop(transfer, target);
        board.Vm.EndDrag();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Florian Emmering 11/2", session.Incident.LeadershipPost.Fuehrungsfahrzeug);
        Assert.Equal("Florian Emmering 11/2", Named<TextBlock>(board.View, "ElFahrzeug").Text);
        Assert.Null(NodeOfUnit(session, unit));
        Assert.DoesNotContain(board.Vm.UnplacedUnits, u => u.Id == unit);
        Assert.DoesNotContain("drop-target", el.Classes);
        Assert.True(string.IsNullOrEmpty(hint.Text));
        Capture(board.Window, "fuehrung-el-dropped.png");

        // The Fahrzeug it replaced is one RÜCKGÄNGIG away.
        var notice = Assert.IsType<UndoNoticeViewModel>(board.Workspace.UndoNotice);
        Assert.Equal("„Florian Emmering 11/2“ ist Führungsfahrzeug der Einsatzleitung.", notice.Message);
        notice.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Florian Emmering 12/1", Named<TextBlock>(board.View, "ElFahrzeug").Text);
        Assert.Contains(board.Vm.UnplacedUnits, u => u.Id == unit);
    }

    // Feedback on v0.10.0-beta.1: FFB 1/12/1 dropped on an Einsatzleitung with no Rufname yet gives
    // it that Rufname, and the strip no longer lists it as nicht zugeordnet.
    [AvaloniaFact]
    public void Dropping_a_unit_on_an_einsatzleitung_without_a_rufname_names_it_and_empties_the_strip()
    {
        var board = Show(more: s =>
        {
            s.UpdateLeadershipPost("Feuerwehrhaus Emmering", null, null, new Funkgruppen(["FW_EMMERING 1000"], ["307_F"]), null);
            s.AddForceUnit("FFB", 3, "FFB 1/12/1", scbaCount: 0, officerCount: 1);
            var spare = s.Incident.Forces.Single(u => u.CallSign == "Florian Emmering 11/2").Id;
            s.MoveForceUnit(spare, s.Incident.CommandNodes.Single(n => n.Name == "Abschnitt 2 Süd").Id);
        });
        var session = board.Session!;
        var unit = UnitId(board, "FFB 1/12/1");
        var target = Named<TextBlock>(board.View, "ElFahrzeug");
        using var transfer = Dragging(unit);
        Capture(board.Window, "fuehrung-el-fahrzeug-before.png");

        Over(transfer, target);
        Drop(transfer, target);
        Dispatcher.UIThread.RunJobs();
        Capture(board.Window, "fuehrung-el-fahrzeug-after.png");

        Assert.Equal(("FFB 1/12/1", "FFB 1/12/1"), (session.Incident.LeadershipPost.Fuehrungsfahrzeug, session.Incident.LeadershipPost.Rufname));
        Assert.Empty(board.Vm.UnplacedUnits);
        Assert.False(board.View.GetControl<Border>("UnplacedStrip").IsEffectivelyVisible);
    }

    // The board's refusal stands at its head; RÜCKGÄNGIG pressed with the board scrolled down still shows it.
    [AvaloniaFact]
    public void A_refused_undo_scrolls_the_board_up_to_its_reason()
    {
        var board = ShowSmall();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Steinhöring 40/1");
        Assert.True(board.Vm.MoveUnit(unit, NodeId(session, "Abschnitt 2 Süd")));
        session.DissolveCommandNode(NodeId(session, "Bereitstellung Marktplatz"));
        var scroll = board.View.GetControl<ScrollViewer>("BoardScroll");
        scroll.Offset = new Vector(0, scroll.Extent.Height);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.Y > 100, $"offset {scroll.Offset.Y}");

        Assert.IsType<UndoNoticeViewModel>(board.Workspace.UndoNotice).UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(board.Vm.ActionError);
        Assert.True(scroll.Offset.Y < 1, $"offset {scroll.Offset.Y}");
        Capture(board.Window, "fuehrung-undo-refused.png");
    }

    [AvaloniaFact]
    public void The_einsatzleitung_refuses_its_own_fuehrungsfahrzeug_and_a_dragged_card()
    {
        var board = Show();
        var session = board.Session!;
        session.AddForceUnit("FF Emmering", 3, "Florian Emmering 12/1", scbaCount: 0, officerCount: 1);
        Dispatcher.UIThread.RunJobs();
        var el = board.View.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ElCard");
        var target = Named<TextBlock>(board.View, "ElFahrzeug");

        // The Führungsfahrzeug counts as placed at the Einsatzleitung, so the strip no longer lists it;
        // a drag that started before a peer made it the Führungsfahrzeug still meets the refusal.
        using var same = Dragging(session.Incident.Forces.Single(u => u.CallSign == "Florian Emmering 12/1").Id);
        Assert.Equal(DragDropEffects.None, Over(same, target).DragEffects);
        Assert.DoesNotContain("drop-target", el.Classes);

        using var card = DraggingNode(NodeId(session, "Abschnitt 2 Süd"));
        Assert.Equal(DragDropEffects.None, Over(card, target).DragEffects);
        Drop(card, target);
        Assert.DoesNotContain("drop-target", el.Classes);
        Assert.Equal("Florian Emmering 12/1", session.Incident.LeadershipPost.Fuehrungsfahrzeug);
    }

    [AvaloniaFact]
    public void A_partner_card_refuses_a_unit_and_nothing_moves()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Aich 40/1");
        var polizei = Card(board.View, "Polizei");
        using var transfer = Dragging(unit);

        var over = Over(transfer, NameOf(polizei));
        Drop(transfer, NameOf(polizei));

        Assert.Equal(DragDropEffects.None, over.DragEffects);
        Assert.DoesNotContain("drop-target", polizei.Classes);
        Assert.Equal(NodeId(session, "Abschnitt 2 Süd"), NodeOfUnit(session, unit));
    }

    // A no-drop cursor alone left the Lagebuchführer guessing: the board says why, at its foot, and
    // dims what is held where it came from.
    [AvaloniaFact]
    public void A_unit_held_over_a_partner_is_dimmed_at_home_and_the_board_says_why_not()
    {
        var board = Show();
        var unit = UnitId(board, "Florian Aich 40/1");
        var banner = board.View.GetControl<Border>("DropRefusalBanner");
        var row = board.View.GetVisualDescendants().OfType<Grid>()
            .Single(g => g.Classes.Contains("unit-row") && g.DataContext is BoardUnitRow r && r.Id == unit);
        using var transfer = Dragging(unit);
        board.Vm.BeginDrag(unit);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("dragged", row.Classes);
        Assert.False(banner.IsVisible);

        Over(transfer, NameOf(Card(board.View, "Polizei")));

        Assert.True(banner.IsEffectivelyVisible);
        Assert.Equal(Incident.PartnerLeadsNoUnits, board.View.GetControl<TextBlock>("DropRefusalText").Text);
        Capture(board.Window, "fuehrung-drop-refused.png");

        // Over a card that takes it the reason goes, and with the drag the dimming.
        Over(transfer, NameOf(Card(board.View, "Abschnitt 1 Nord")));
        Assert.False(banner.IsVisible);
        Drop(transfer, NameOf(Card(board.View, "Abschnitt 1 Nord")));
        board.Vm.EndDrag();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(board.View.GetVisualDescendants().OfType<Grid>(), g => g.Classes.Contains("dragged"));
    }

    [AvaloniaFact]
    public void A_card_held_where_the_rules_refuse_it_shows_the_rule()
    {
        var board = Show();
        var session = board.Session!;
        var nord = Card(board.View, "Abschnitt 1 Nord");
        using var transfer = DraggingNode(NodeId(session, "Abschnitt 1 Nord"));
        board.Vm.BeginNodeDrag(NodeId(session, "Abschnitt 1 Nord"));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("dragged", nord.Classes);

        // Nord leads Dach, so it cannot become an Unterabschnitt of Süd.
        var over = Over(transfer, IntoStripOf(Card(board.View, "Abschnitt 2 Süd")));

        Assert.Equal(DragDropEffects.None, over.DragEffects);
        Assert.Equal("Erst die Unterabschnitte verschieben.", board.View.GetControl<TextBlock>("DropRefusalText").Text);
        Capture(board.Window, "fuehrung-card-drop-refused.png");
        board.Vm.EndNodeDrag();
        Dispatcher.UIThread.RunJobs();
        Assert.False(board.View.GetControl<Border>("DropRefusalBanner").IsVisible);
        Assert.DoesNotContain("dragged", nord.Classes);
    }

    [AvaloniaFact]
    public void A_unit_dropped_on_its_own_card_is_refused()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Aich 40/1");
        using var transfer = Dragging(unit);

        var over = Over(transfer, NameOf(Card(board.View, "Abschnitt 2 Süd")));

        Assert.Equal(DragDropEffects.None, over.DragEffects);
        Assert.Equal(NodeId(session, "Abschnitt 2 Süd"), NodeOfUnit(session, unit));
    }

    [AvaloniaFact]
    public void The_picker_on_a_card_row_moves_the_unit()
    {
        var board = Show();
        var session = board.Session!;
        var unit = UnitId(board, "Florian Steinhöring 40/1");
        var picker = Card(board.View, "Bereitstellung Marktplatz").GetVisualDescendants().OfType<NodeChoicePicker>()
            .Single(p => p.DataContext is BoardUnitRow row && row.Id == unit);
        var button = picker.GetControl<Button>("PickerButton");
        Assert.Equal("Bereitstellung Marktplatz", picker.Label);

        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var content = ((Flyout)button.Flyout).Content as Control;
        var pick = content!.GetVisualDescendants().OfType<Button>()
            .Single(b => b.DataContext is NodeChoice { Label: "Abschnitt 1 Nord / Dach" });
        pick.Command!.Execute(null);
        button.Flyout.Hide();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(NodeId(session, "Dach"), NodeOfUnit(session, unit));
        Assert.Contains(board.Vm.Sections.Single(c => c.Name == "Abschnitt 1 Nord").Children.Single().Units, u => u.Id == unit);
    }

    // The card already names where a unit sits, so the picker repeating it cost every unit a line
    // of its own. It is an icon at the end of the strength line now; its tooltip still names it.
    [AvaloniaFact]
    public void A_unit_row_moves_through_an_icon_beside_its_strength_not_a_line_of_its_own()
    {
        var board = Show();
        var rows = board.View.GetVisualDescendants().OfType<Grid>()
            .Where(g => g.DataContext is BoardUnitRow && g.Children.OfType<NodeChoicePicker>().Any())
            .ToList();
        Assert.NotEmpty(rows);

        foreach (var row in rows)
        {
            var picker = row.Children.OfType<NodeChoicePicker>().Single();
            var strength = row.Children.OfType<TextBlock>().Single(t => t.Name == "UnitStrength");
            var button = picker.GetControl<Button>("PickerButton");
            Assert.True(button.IsEffectivelyVisible);
            Assert.DoesNotContain(button.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
            Assert.Contains(button.GetVisualDescendants().OfType<PathIcon>(), i => i.IsEffectivelyVisible);
            Assert.Equal(((BoardUnitRow)row.DataContext!).NodeLabel, ToolTip.GetTip(button));

            // Same line: the strength's vertical middle lies within the button.
            var top = button.TranslatePoint(default, row)!.Value.Y;
            var middle = strength.TranslatePoint(default, row)!.Value.Y + (strength.Bounds.Height / 2);
            Assert.True(
                middle >= top && middle <= top + button.Bounds.Height,
                $"strength middle {middle} outside the picker's {top}..{top + button.Bounds.Height}");
        }
    }

    [AvaloniaFact]
    public void A_read_only_incident_disables_every_board_button_and_refuses_a_drop()
    {
        var board = ShowReadOnly();
        var view = board.View;
        Assert.True(board.Vm.IsReadOnly);

        // The board's own buttons; the scroll bar still scrolls a closed Einsatz.
        var buttons = view.GetControl<StackPanel>("BoardRoot").GetVisualDescendants().OfType<Button>().ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.False(b.IsEffectivelyEnabled, $"{b.Name} {b.Content} is enabled"));
        Assert.All(
            view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("unit-grip")).ToList(),
            g => Assert.False(g.IsVisible));

        var unitRow = board.Vm.Sections.Single(c => c.Name == "Abschnitt 2 Süd").Units.Single();
        var before = unitRow.NodeLabel;
        using var transfer = Dragging(unitRow.Id);
        var target = NameOf(Card(view, "Bereitstellung Marktplatz"));
        var over = Over(transfer, target);
        Drop(transfer, target);

        Assert.Equal(DragDropEffects.None, over.DragEffects);
        Assert.Equal(before, board.Vm.Sections.Single(c => c.Name == "Abschnitt 2 Süd").Units.Single().NodeLabel);
    }

    // The Führungsstufe was dropped: the Einsatzleitung card carries neither a picker nor a Vorschlag.
    [AvaloniaFact]
    public void The_einsatzleitung_card_offers_no_fuehrungsstufe()
    {
        var board = Show();
        var card = Named<Border>(board.View, "ElCard");

        Assert.DoesNotContain(
            card.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text is { } text && text.Contains("STUFE", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(card.GetVisualDescendants().OfType<Button>(), b => b.Name == "StufeButton");
    }

    private static DataTransfer DraggingNode(Guid id)
    {
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(LeadershipView.NodeDragFormat, id.ToString()));
        return transfer;
    }

    // The card's own head and strip, matched by its node so a lookup never strays into another card.
    private static Border HeaderOf(Border card) =>
        card.GetVisualDescendants().OfType<Border>().First(b => b.Name == "NodeCardHeader" && ReferenceEquals(b.DataContext, card.DataContext));

    private static Border IntoStripOf(Border card) =>
        card.GetVisualDescendants().OfType<Border>().First(b => b.Name == "NodeIntoStrip" && ReferenceEquals(b.DataContext, card.DataContext));

    private static string[] TopLevelOrder(LocalIncidentSession session) =>
        [
            .. session.Incident.CommandNodes
                .Where(n => n.IsLive && CommandNodeMoves.IsSiblingAt(n, null))
                .Select(n => n.Name),
        ];

    // The card's own SUMME, matched by its node so a lookup never strays into another card.
    private static TextBlock SumOf(Border card) =>
        card.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "NodeStrengthTotalText" && ReferenceEquals(t.DataContext, card.DataContext));

    [AvaloniaFact]
    public void Each_card_sums_its_kraefte_with_its_unterabschnitte_and_in_line_with_the_columns()
    {
        var board = Show();
        var nord = Card(board.View, "Abschnitt 1 Nord");

        // Nord: Emmering 40/1 (0/1/8/9, AGT 4) and Aich 44/1 (0/1/8/9, AGT 2), Dach's Emmering 30/1 (0/1/2/3).
        Assert.Equal("0/3/18/21", SumOf(nord).Text);
        Assert.Equal("0/1/2/3", SumOf(Card(board.View, "Dach")).Text);
        Assert.True(SumOf(nord).IsEffectivelyVisible);
        Assert.DoesNotContain(
            Card(board.View, "Polizei").GetVisualDescendants().OfType<TextBlock>(),
            t => t.Name == "NodeStrengthTotalText" && t.IsEffectivelyVisible);

        // Dach hangs below Nord on the chart, so Nord's row says it counts it; its right edge lines up
        // with the STÄRKE column.
        TextBlock LabelOf(Border card) =>
            card.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "NodeStrengthLabel" && ReferenceEquals(t.DataContext, card.DataContext));
        Assert.Equal("SUMME INKL. UA", LabelOf(nord).Text);
        Assert.Equal("SUMME", LabelOf(Card(board.View, "Dach")).Text);
        var unitStrength = nord.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == "0/1/8/9" && t.DataContext is BoardUnitRow);
        var sumRight = SumOf(nord).TranslatePoint(new Point(SumOf(nord).Bounds.Width, 0), nord)!.Value.X;
        var unitRight = unitStrength.TranslatePoint(new Point(unitStrength.Bounds.Width, 0), nord)!.Value.X;
        Assert.True(Math.Abs(sumRight - unitRight) <= 1.0, $"SUMME ends at {sumRight}, the units' Stärke at {unitRight}");
    }

    // The org chart's lines: down from the Einsatzleitung to a bus over the sections and from the bus
    // to each section; the same from Nord to its Unterabschnitte. Checked where they land, in the
    // chart's coordinates, within a pixel.
    [AvaloniaFact]
    public void Lines_join_the_einsatzleitung_to_each_section_and_an_abschnitt_to_its_unterabschnitte()
    {
        var board = Show(more: s => s.AddCommandNode(CommandNodeKind.Unterabschnitt, "Keller", NodeId(s, "Abschnitt 1 Nord")));
        var chart = board.View.GetControl<StackPanel>("OrgChart");
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1.0;

        List<(Point From, Point To)> LinesOf(OrgChildrenPanel panel) =>
            [.. panel.Segments.Select(s => (panel.TranslatePoint(s.From, chart)!.Value, panel.TranslatePoint(s.To, chart)!.Value))];
        Point BottomCentre(Border b) => b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height), chart)!.Value;
        Point TopCentre(Border b) => b.TranslatePoint(new Point(b.Bounds.Width / 2, 0), chart)!.Value;

        void AssertJoined(OrgChildrenPanel panel, Border head, IEnumerable<Border> children)
        {
            var lines = LinesOf(panel);
            var from = BottomCentre(head);
            Assert.Contains(lines, l => Near(l.From.X, from.X) && Near(l.From.Y, from.Y) && Near(l.To.X, from.X));
            var bus = lines.Single(l => Near(l.From.Y, l.To.Y));
            foreach (var child in children)
            {
                var top = TopCentre(child);
                Assert.InRange(top.X, bus.From.X - 1, bus.To.X + 1);
                Assert.Contains(lines, l => Near(l.To.X, top.X) && Near(l.To.Y, top.Y) && Near(l.From.Y, bus.From.Y));
            }
        }

        var sectionsPanel = board.View.GetControl<ItemsControl>("SectionCards").ItemsPanelRoot as OrgChildrenPanel;
        Assert.NotNull(sectionsPanel);
        AssertJoined(
            sectionsPanel,
            Named<Border>(board.View, "ElCard"),
            Cards(board.View.GetControl<ItemsControl>("SectionCards")).Where(c => c.DataContext is BoardNodeCard { IsUnterabschnitt: false }));

        var nord = Card(board.View, "Abschnitt 1 Nord");
        var nordPanel = board.View.GetVisualDescendants().OfType<OrgChildrenPanel>()
            .Single(p => p.Children.Count > 0 && p.DataContext is BoardNodeCard { Name: "Abschnitt 1 Nord" });
        var dach = Card(board.View, "Dach");
        var keller = Card(board.View, "Keller");
        AssertJoined(nordPanel, nord, [dach, keller]);
        Assert.True(TopCentre(dach).X < BottomCentre(nord).X && BottomCentre(nord).X < TopCentre(keller).X);
        Capture(board.Window, "fuehrung-board-tree.png");
    }

    // Field report: a new Unterabschnitt's line appeared only after scrolling. Adding it re-laid out
    // its branch but left the chart's size alone, so the drawer was never asked to draw again.
    [AvaloniaFact]
    public void A_new_unterabschnitts_line_is_drawn_at_once()
    {
        var board = Show();
        using (board.Window.CaptureRenderedFrame())
        {
            // The first frame, with Süd still on its own.
        }

        board.Session!.AddCommandNode(CommandNodeKind.Unterabschnitt, "Keller", NodeId(board.Session, "Abschnitt 2 Süd"));
        Dispatcher.UIThread.RunJobs();

        var panel = board.View.GetVisualDescendants().OfType<OrgChildrenPanel>()
            .Single(p => p.Children.Count > 0 && p.DataContext is BoardNodeCard { Name: "Abschnitt 2 Süd" });
        var drop = panel.Segments[0];
        var middle = panel.TranslatePoint(new Point(drop.From.X, (drop.From.Y + drop.To.Y) / 2), board.Window)!.Value;
        Assert.True(LinePixelsAround(board.Window, middle) > 0, $"no line drawn at {middle}");
    }

    // Pixels of the chart's line within a few pixels of a point. The line may fall between two
    // pixels and be drawn half-strength on both, so anything at least a third of the way from the
    // chart's ground to the line colour counts.
    private static int LinePixelsAround(Window window, Point point)
    {
        Assert.True(Application.Current!.TryFindResource("BorderStrongColor", Application.Current!.ActualThemeVariant, out var value));
        var line = Assert.IsType<Avalonia.Media.Color>(value);
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = new FramePixels(frame);
        var ground = pixels.Raw((int)point.X - 8, (int)point.Y);
        var count = 0;
        for (var y = (int)point.Y - 3; y <= (int)point.Y + 3; y++)
        {
            for (var x = (int)point.X - 3; x <= (int)point.X + 3; x++)
            {
                var raw = pixels.Raw(x, y);
                if (IsLine(raw, ground, 0, line.R) && IsLine(raw, ground, 8, line.G) && IsLine(raw, ground, 16, line.B))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static bool IsLine(int raw, int ground, int shift, byte line)
    {
        var from = (ground >> shift) & 0xFF;
        var at = (raw >> shift) & 0xFF;
        return at - from >= (line - from) / 3 && at <= line + 2;
    }

    [AvaloniaFact]
    public void Polizei_and_rettungsdienst_are_offered_once_and_weitere_always()
    {
        var empty = Show(filled: false);
        Assert.True(empty.View.GetControl<Button>("AddPolizeiButton").IsEffectivelyEnabled);
        Assert.True(empty.View.GetControl<Button>("AddRettungsdienstButton").IsEffectivelyEnabled);

        var board = Show();
        var polizei = board.View.GetControl<Button>("AddPolizeiButton");

        Assert.False(polizei.IsEffectivelyEnabled);
        Assert.False(board.View.GetControl<Button>("AddRettungsdienstButton").IsEffectivelyEnabled);
        Assert.True(board.View.GetControl<Button>("AddPartnerButton").IsEffectivelyEnabled);
        Assert.Equal("Einsatzleitung Polizei ist bereits eingetragen", ToolTip.GetTip(polizei));
        Assert.True(ToolTip.GetShowOnDisabled(polizei));
    }

    [AvaloniaFact]
    public void The_drop_strips_show_only_while_a_card_is_dragged()
    {
        var board = Show();
        var nord = Card(board.View, "Abschnitt 1 Nord");
        var end = board.View.GetControl<Border>("NodeEndStrip");

        Assert.False(end.IsEffectivelyVisible);
        Assert.False(IntoStripOf(nord).IsEffectivelyVisible);

        board.Vm.BeginNodeDrag(NodeId(board.Session!, "Abschnitt 2 Süd"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(end.IsEffectivelyVisible);
        Assert.True(IntoStripOf(nord).IsEffectivelyVisible);
        Assert.False(IntoStripOf(Card(board.View, "Dach")).IsEffectivelyVisible);
        Assert.False(IntoStripOf(Card(board.View, "Bereitstellung Marktplatz")).IsEffectivelyVisible);

        board.Vm.EndNodeDrag();
        Dispatcher.UIThread.RunJobs();
        Assert.False(end.IsEffectivelyVisible);
    }

    // The strips used to appear above each card's buttons and above the add buttons, so every card
    // grew and the chart moved under the pointer the moment a drag started. Now they take the
    // place of those button rows.
    [AvaloniaFact]
    public void Starting_a_card_drag_moves_no_card_and_no_unit()
    {
        var board = Show();
        Rect PlaceOf(Control c) =>
            new(c.TranslatePoint(default, board.Window)!.Value, c.Bounds.Size);
        var watched = new Control[]
        {
            Card(board.View, "Abschnitt 1 Nord"),
            Card(board.View, "Abschnitt 2 Süd"),
            Card(board.View, "Dach"),
            board.View.GetControl<Border>("UnplacedStrip"),
        };
        var before = watched.Select(PlaceOf).ToList();

        board.Vm.BeginNodeDrag(NodeId(board.Session!, "Bereitstellung Marktplatz"));
        Dispatcher.UIThread.RunJobs();

        Assert.True(IntoStripOf(Card(board.View, "Abschnitt 2 Süd")).IsEffectivelyVisible);
        Assert.True(board.View.GetControl<Border>("NodeEndStrip").IsEffectivelyVisible);
        var after = watched.Select(PlaceOf).ToList();
        for (var i = 0; i < watched.Length; i++)
        {
            Assert.True(
                Math.Abs(before[i].X - after[i].X) <= 0.5 && Math.Abs(before[i].Y - after[i].Y) <= 0.5
                    && Math.Abs(before[i].Height - after[i].Height) <= 0.5,
                $"{watched[i].Name} {before[i]} -> {after[i]}");
        }

        Capture(board.Window, "fuehrung-board-node-drag.png");
    }

    [AvaloniaFact]
    public void A_grip_is_a_target_the_height_of_its_row_not_just_its_dots()
    {
        var board = Show();
        var grips = board.View.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("unit-grip") && b.IsEffectivelyVisible).ToList();

        Assert.NotEmpty(grips);
        Assert.All(grips, g => Assert.True(g.Bounds.Width >= 19.5 && g.Bounds.Height >= 23.5, $"{g.Name} {g.Bounds.Size}"));
    }

    [AvaloniaFact]
    public void A_cards_grip_fills_its_head_however_tall_the_head_grows()
    {
        var board = Show();
        var card = Card(board.View, "Abschnitt 1 Nord");
        var header = HeaderOf(card);
        var grip = header.GetVisualDescendants().OfType<Border>().First(b => b.Name == "NodeGrip");

        Assert.True(header.Bounds.Height > 30, $"the head holds more than one line: {header.Bounds.Height}");
        Assert.True(
            Math.Abs(grip.Bounds.Height + grip.Margin.Top + grip.Margin.Bottom - header.Bounds.Height) <= 1.0,
            $"grip {grip.Bounds.Height} in a head of {header.Bounds.Height}");
    }

    [AvaloniaFact]
    public void Every_card_but_a_partners_has_a_grip_to_move_it()
    {
        var board = Show();

        Border GripOf(string name) =>
            Card(board.View, name).GetVisualDescendants().OfType<Border>().First(b => b.Name == "NodeGrip");

        Assert.True(GripOf("Abschnitt 1 Nord").IsEffectivelyVisible);
        Assert.True(GripOf("Dach").IsEffectivelyVisible);
        Assert.True(GripOf("Bereitstellung Marktplatz").IsEffectivelyVisible);
        Assert.False(GripOf("Rettungsdienst").IsEffectivelyVisible);
        Assert.Equal("Abschnitt verschieben", AutomationProperties.GetName(GripOf("Dach")));
    }

    [AvaloniaFact]
    public void Dropping_a_card_on_another_cards_head_places_it_before_that_card()
    {
        var board = Show();
        var session = board.Session!;
        var sued = NodeId(session, "Abschnitt 2 Süd");
        var nordHead = HeaderOf(Card(board.View, "Abschnitt 1 Nord"));
        using var transfer = DraggingNode(sued);
        board.Vm.BeginNodeDrag(sued);
        Dispatcher.UIThread.RunJobs();

        var over = Over(transfer, nordHead);
        Assert.Equal(DragDropEffects.Move, over.DragEffects);
        Assert.Contains("drop-target", nordHead.Classes);

        // The cards stand side by side, so "before Nord" is a bar left of Nord's card, not a line above its head.
        var nordCard = Card(board.View, "Abschnitt 1 Nord");
        Assert.Contains("drop-before", nordCard.Classes);
        var bar = nordCard.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DropBeforeBar");
        Assert.True(bar.IsEffectivelyVisible);
        Assert.True(bar.TranslatePoint(default, nordCard)!.Value.X <= 2, "the bar runs down the card's left edge");
        Assert.DoesNotContain(
            Cards(board.View).Where(c => !ReferenceEquals(c, nordCard)),
            c => c.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "DropBeforeBar" && b.IsEffectivelyVisible));
        Capture(board.Window, "fuehrung-board-move.png");
        Drop(transfer, nordHead);
        board.Vm.EndNodeDrag();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(Cards(board.View), c => c.Classes.Contains("drop-before"));

        Assert.Equal(["Bereitstellung Marktplatz", "Abschnitt 2 Süd", "Abschnitt 1 Nord"], TopLevelOrder(session));
        Assert.Equal("Abschnitt 2 Süd", board.Vm.Sections[1].Name);
    }

    [AvaloniaFact]
    public void Dropping_an_abschnitt_on_another_ones_strip_makes_it_an_unterabschnitt()
    {
        var board = Show();
        var session = board.Session!;
        var sued = NodeId(session, "Abschnitt 2 Süd");
        using var transfer = DraggingNode(sued);
        board.Vm.BeginNodeDrag(sued);
        Dispatcher.UIThread.RunJobs();
        var strip = IntoStripOf(Card(board.View, "Abschnitt 1 Nord"));

        Assert.Equal(DragDropEffects.Move, Over(transfer, strip).DragEffects);
        Drop(transfer, strip);
        board.Vm.EndNodeDrag();
        Dispatcher.UIThread.RunJobs();

        var moved = session.Incident.FindCommandNode(sued)!;
        Assert.Equal((CommandNodeKind.Unterabschnitt, NodeId(session, "Abschnitt 1 Nord")), (moved.Kind, moved.ParentId));
        var card = Card(board.View, "Abschnitt 2 Süd");
        Assert.Contains("UEAL", card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("field-label")).Select(t => t.Text));
    }

    [AvaloniaFact]
    public void Dropping_an_unterabschnitt_on_the_end_strip_makes_it_the_last_abschnitt()
    {
        var board = Show();
        var session = board.Session!;
        var dach = NodeId(session, "Dach");
        using var transfer = DraggingNode(dach);
        board.Vm.BeginNodeDrag(dach);
        Dispatcher.UIThread.RunJobs();
        var end = board.View.GetControl<Border>("NodeEndStrip");

        Assert.Equal(DragDropEffects.Move, Over(transfer, end).DragEffects);
        Drop(transfer, end);
        board.Vm.EndNodeDrag();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Bereitstellung Marktplatz", "Abschnitt 1 Nord", "Abschnitt 2 Süd", "Dach"], TopLevelOrder(session));
        Assert.Equal(CommandNodeKind.Abschnitt, session.Incident.FindCommandNode(dach)!.Kind);
    }

    [AvaloniaFact]
    public void An_abschnitt_leading_unterabschnitte_cannot_be_dropped_into_another()
    {
        var board = Show();
        var session = board.Session!;
        var nord = NodeId(session, "Abschnitt 1 Nord");
        using var transfer = DraggingNode(nord);
        board.Vm.BeginNodeDrag(nord);
        Dispatcher.UIThread.RunJobs();
        var strip = IntoStripOf(Card(board.View, "Abschnitt 2 Süd"));

        Assert.Equal(DragDropEffects.None, Over(transfer, strip).DragEffects);
        Assert.DoesNotContain("drop-target", strip.Classes);
        Drop(transfer, strip);

        Assert.Null(session.Incident.FindCommandNode(nord)!.ParentId);
    }

    // The Funkgruppen chips on the board, lit or not.
    private static List<Border> FunkChips(Visual root) =>
        root.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("funk-chip") && b.IsEffectivelyVisible).ToList();

    // "FW_EMMERING 1000" is the TMO of the Einsatzleitung, Abschnitt 1 Nord and Abschnitt 2 Süd: the
    // pointer on the Einsatzleitung's lights all three and no DMO, and leaving turns them off again.
    [AvaloniaFact]
    public void Hovering_a_funkgruppe_lights_up_every_card_that_has_it()
    {
        var board = Show();
        Capture(board.Window, "funkgruppe-before.png");
        var elTmo = FunkChips(Named<ItemsControl>(board.View, "ElTmo")).Single();

        Hover(board.Window, elTmo);

        // The fade runs on the wall clock, not on render ticks: let it finish before the screenshot,
        // as ContactsTabRenderTests does. Screenshot path only, so no assertion waits on it.
        if (Environment.GetEnvironmentVariable("RENDER_OUT") is not null)
        {
            var settle = System.Diagnostics.Stopwatch.StartNew();
            while (settle.ElapsedMilliseconds < 550)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
            }
        }

        Capture(board.Window, "funkgruppe-after.png");

        var lit = FunkChips(board.View).Where(b => b.Classes.Contains("linked")).ToList();
        Assert.Equal(3, lit.Count);
        Assert.All(lit, b => Assert.Equal("FW_EMMERING 1000", Assert.IsType<FunkgruppeLine>(b.DataContext).Text));
        Assert.Contains(elTmo, lit);

        board.Window.MouseMove(new Point(2, 2));
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(FunkChips(board.View), b => b.Classes.Contains("linked"));
    }

    // The chip under the pointer goes away without the pointer moving (a peer renames the
    // Abschnitt's TMO): the one hovered is gone, so the others that shared it go dark too.
    // Nord, well inside the window, keeps its place, so whatever lies under the pointer
    // afterwards is its new line, shown once and lit by nothing.
    [AvaloniaFact]
    public void A_hovered_funkgruppe_removed_by_a_refresh_turns_the_highlight_off()
    {
        var board = Show();
        var nordCard = Card(board.View, "Abschnitt 1 Nord");
        Hover(board.Window, FunkChips(nordCard).Single(b => b.DataContext is FunkgruppeLine { Text: "FW_EMMERING 1000" }));
        Assert.Equal(3, FunkChips(board.View).Count(b => b.Classes.Contains("linked")));

        var session = Assert.IsType<LocalIncidentSession>(board.Session);
        var nord = session.Incident.CommandNodes.Single(n => n.Name == "Abschnitt 1 Nord");
        var renamed = new Funkgruppen(["FW_NORD 1001"], nord.Funkgruppen.Dmo);
        session.UpdateCommandNode(
            nord.Id, nord.Name, nord.Auftrag, nord.Standort, nord.Funkgruppe, nord.Rufname, nord.Telefon, renamed, nord.Fuehrungsfahrzeug);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, FunkChips(board.View).Count(b => b.DataContext is FunkgruppeLine { Text: "FW_EMMERING 1000" }));
        Assert.DoesNotContain(FunkChips(board.View), b => b.Classes.Contains("linked"));
    }

    // The pointer moved onto the centre of the control, as a mouse resting on it.
    private static void Hover(Window window, Control control)
    {
        var centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        window.MouseMove(Assert.NotNull(centre));
        Dispatcher.UIThread.RunJobs();
    }

    // #926: a Wasserrettung leads, and the ELW reaches the ILS on the Wasserrettung's channel.
    private static Board ShowWasserrettungLead() =>
        Show(more: s =>
        {
            s.AddCommandNode(CommandNodeKind.Partner, "Wasserrettung", null, funkgruppen: new Funkgruppen(["WR_FFB"], null));
            s.SetLagefuehrung(s.Incident.CommandNodes[^1].Id);
            s.SetDispatchChannel("TMO WR_FFB");
        });

    private static bool IsShownOn(Border card, string name) =>
        card.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);

    private static Border ElCardBorder(Visual root) =>
        root.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ElCard");

    [AvaloniaFact]
    public void The_Leitstelle_badge_shows_the_channel_and_the_partner_in_the_lead_carries_the_badge()
    {
        var board = ShowWasserrettungLead();
        var view = board.View;

        Assert.Equal("ILS · TMO WR_FFB", view.GetControl<TextBlock>("DispatchCentreText").Text);
        var wr = Card(view, "Wasserrettung");
        Assert.True(IsShownOn(wr, "NodeLagefuehrungBadge"));
        Assert.False(IsShownOn(wr, "NodeTakeLagefuehrungButton"));
        Assert.False(IsShownOn(Card(view, "Polizei"), "NodeLagefuehrungBadge"));
        Assert.True(IsShownOn(Card(view, "Polizei"), "NodeTakeLagefuehrungButton"));
        Assert.False(IsShownOn(Card(view, "Abschnitt 1 Nord"), "NodeTakeLagefuehrungButton"));
        var el = ElCardBorder(view);
        Assert.False(IsShownOn(el, "ElLagefuehrungBadge"));
        Assert.True(IsShownOn(el, "ElTakeLagefuehrungButton"));

        Capture(board.Window, "fuehrung-lagefuehrung-wasserrettung.png");
    }

    [AvaloniaFact]
    public void Pressing_LAGEFUEHRUNG_on_the_Einsatzleitung_takes_it_back()
    {
        var board = ShowWasserrettungLead();
        var view = board.View;

        Press(Named<Button>(ElCardBorder(view), "ElTakeLagefuehrungButton"));

        Assert.Null(board.Session!.Incident.Lagefuehrung);
        Assert.True(IsShownOn(ElCardBorder(view), "ElLagefuehrungBadge"));
        Assert.False(IsShownOn(Card(view, "Wasserrettung"), "NodeLagefuehrungBadge"));
    }

    [AvaloniaFact]
    public void A_lone_Feuerwehr_shows_no_Lagefuehrung()
    {
        var board = Show(filled: false);

        Assert.False(IsShownOn(ElCardBorder(board.View), "ElLagefuehrungBadge"));
        Assert.False(IsShownOn(ElCardBorder(board.View), "ElTakeLagefuehrungButton"));
        Assert.Equal("ILS", board.View.GetControl<TextBlock>("DispatchCentreText").Text);
    }

    [AvaloniaFact]
    public void Pressing_the_Leitstelle_badge_opens_the_channel_dialog()
    {
        var board = ShowWasserrettungLead();

        Press(board.View.GetControl<Button>("DispatchCentreBadge"));

        var dialog = board.Workspace.PendingDispatchChannelDialog;
        Assert.NotNull(dialog);
        Assert.Equal("TMO WR_FFB", dialog.Channel);
    }

    [AvaloniaFact]
    public void The_Leitstelle_badge_is_off_on_a_read_only_Einsatz()
    {
        var board = ShowReadOnly();

        Assert.False(board.View.GetControl<Button>("DispatchCentreBadge").IsEffectivelyEnabled);
    }

    [AvaloniaFact]
    public void The_channel_dialog_renders_with_the_recorded_channel()
    {
        var clock = new FixedClock();
        var session = NewSession(new FakeStore(), clock);
        session.SetDispatchChannel("TMO WR_FFB");
        var vm = new DispatchChannelDialogViewModel(session, WorkspaceRenderHelper.MasterData());
        var window = new Window { Content = new DispatchChannelDialogView { DataContext = vm }, Width = 900, Height = 520 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Kanal zur ILS", window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DispatchChannelDialogTitle").Text);
        Assert.Equal("TMO WR_FFB", window.GetVisualDescendants().OfType<AutoCompleteBox>().Single(b => b.Name == "DispatchChannelBox").Text);

        Capture(window, "fuehrung-kanal-zur-ils-dialog.png");
    }

    private static void Capture(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("RENDER_OUT");
        if (dir is null)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Join(dir, name), PngBitmapEncoderOptions.Default);
    }
}
