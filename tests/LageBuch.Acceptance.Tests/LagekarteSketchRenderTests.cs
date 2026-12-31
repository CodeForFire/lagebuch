using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Theme;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

/// <summary>LINIEN UND FLÄCHEN beside and on the Lagekarte (#1102), worked with a pointer.</summary>
public sealed class LagekarteSketchRenderTests : IDisposable
{
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_area_is_drawn_with_taps_on_the_real_map(bool phone)
    {
        var (window, view, vm, session) = Show(phone);
        using var map = vm;
        Pick(view, "Gefahrenbereich");
        Assert.True(Named<Border>(view, "DrawingBanner").IsEffectivelyVisible);
        Assert.False(Named<Button>(view, "FinishSketchButton").IsEffectivelyEnabled);

        Tap(window, OnMap(view, window, 0.35, 0.60));
        Tap(window, OnMap(view, window, 0.80, 0.65));
        Tap(window, OnMap(view, window, 0.55, 0.85));
        Save(window, phone ? "karte-linien-zeichnen-telefon.png" : "karte-linien-zeichnen.png");
        Tap(window, Middle(Named<Button>(view, "FinishSketchButton"), window));

        var sketch = Assert.Single(session.Incident.MapSketches);
        Assert.Equal(("gefahrenbereich", 3), (sketch.Key, sketch.Points.Count));
        Assert.False(Named<Border>(view, "DrawingBanner").IsVisible);
        Assert.True(Named<Border>(view, "SketchCard").IsEffectivelyVisible);

        // The card opens to give it a name; Enter stores it.
        Tap(window, Middle(Named<TextBox>(view, "SketchNameBox"), window));
        window.KeyTextInput("Nord");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Nord", session.Incident.MapSketches[0].Label);
        Save(window, phone ? "karte-linien-karte-telefon.png" : "karte-linien-karte.png");
        window.Close();
    }

    [AvaloniaFact]
    public void A_name_is_stored_when_its_field_is_left()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1790, 11.2580)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        Tap(window, Middle(Named<TextBox>(view, "SketchNameBox"), window));
        window.KeyTextInput("Süd");

        Named<Button>(view, "SketchToggle").Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Süd", session.Incident.MapSketches[0].Label);
        window.Close();
    }

    [AvaloniaFact]
    public void Dragging_the_map_while_drawing_moves_it_and_adds_no_point()
    {
        var (window, view, vm, _) = Show();
        using var map = vm;
        Pick(view, "Riegelstellung");
        var before = vm.Map.Center;
        var from = OnMap(view, window, 0.5, 0.7);

        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(40, 0));
        window.MouseMove(from + new Vector(90, 0));
        window.MouseUp(from + new Vector(90, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(before, vm.Map.Center);
        Assert.Empty(Assert.IsType<SketchDraft>(vm.Draft).Points);
        window.Close();
    }

    [AvaloniaFact]
    public void The_banner_fits_a_phone_at_200_percent_text()
    {
        TypeScale.Apply(Assert.IsAssignableFrom<Application>(Application.Current), 2.0);
        try
        {
            var (window, view, vm, session) = Show(phone: true, "touch", "large-text");
            using var map = vm;
            Pick(view, "Grenze eines Untereinsatzabschnittes");
            Tap(window, OnMap(view, window, 0.5, 0.7));
            Save(window, "karte-linien-zeichnen-telefon-200.png");
            AssertInside(Named<Border>(view, "DrawingBanner"), Named<Grid>(view, "MapArea"));
            Assert.Single(Assert.IsType<SketchDraft>(vm.Draft).Points);

            // No button may end up beneath the map's tools at the right edge.
            var tools = Named<WrapPanel>(view, "MapButtons").TranslatePoint(default, window)?.X ?? 0;
            var banner = Named<Border>(view, "DrawingBanner");
            Assert.InRange(Middle(banner, window).X + (banner.Bounds.Width / 2), 0, tools);

            vm.CancelDrawingCommand.Execute(null);
            session.AddMapSketch("grenze-untereinsatzabschnitt", "Grenze eines Untereinsatzabschnittes", false, [Marktplatz, new GeoPoint(48.1790, 11.2580)]);
            vm.MapTappedCommand.Execute(Marktplatz);
            Dispatcher.UIThread.RunJobs();
            Save(window, "karte-linien-karte-telefon-200.png");
            AssertInside(Named<Border>(view, "SketchCard"), Named<Grid>(view, "MapArea"));
            var remove = Named<Button>(view, "RemoveSketchButton");
            var given = remove.Bounds.Width;
            remove.Measure(Size.Infinity);
            Assert.True(given >= remove.DesiredSize.Width - 0.5, $"needs {remove.DesiredSize.Width}, has {given}");
            window.Close();
        }
        finally
        {
            TypeScale.Apply(Assert.IsAssignableFrom<Application>(Application.Current), 1.0);
        }
    }

    [AvaloniaFact]
    public void A_point_is_moved_by_dragging_its_handle()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        session.AddMapSign("gesperrt", "Gesperrt", Marktplatz);
        vm.MapTappedCommand.Execute(new GeoPoint(48.1770, 11.2600));
        Dispatcher.UIThread.RunJobs();
        Save(window, "karte-linien-punkte.png");

        // The handle lies above the sign on the same spot.
        var from = Middle(Handles(view)[0], window);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(30, 40));
        window.MouseMove(from + new Vector(60, 80));
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(from + new Vector(60, 80), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        var moved = session.Incident.MapSketches[0].Points[0];
        Assert.NotEqual(Marktplatz, moved);
        Assert.Equal(Marktplatz, session.Incident.MapSigns[0].Position);
        var now = Middle(Handles(view)[0], window);
        Assert.InRange(now.X - from.X, 58, 62);
        Assert.InRange(now.Y - from.Y, 78, 82);
        window.Close();
    }

    [AvaloniaFact]
    public void A_second_finger_on_the_same_handle_does_not_end_the_drag()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        var handle = Handles(view)[0];
        var from = Middle(handle, window);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(60, 0));

        // The headless window has no touch input, so the second finger's events are raised by hand.
        using var finger = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, isPrimary: false);
        var at = from + new Vector(20, 0);
        handle.RaiseEvent(new PointerPressedEventArgs(
            handle, finger, window, at, 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        finger.Capture(handle);
        handle.RaiseEvent(new PointerReleasedEventArgs(
            handle, finger, window, at, 0, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        finger.Capture(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Marktplatz, session.Incident.MapSketches[0].Points[0]);

        // The first one still has the point.
        window.MouseMove(from + new Vector(60, 80));
        window.MouseUp(from + new Vector(60, 80), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var now = Middle(Handles(view)[0], window);
        Assert.InRange(now.X - from.X, 58, 62);
        Assert.InRange(now.Y - from.Y, 78, 82);
        Assert.NotEqual(Marktplatz, session.Incident.MapSketches[0].Points[0]);
        window.Close();
    }

    [AvaloniaFact]
    public void A_point_let_go_beside_the_map_goes_back()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        var from = Middle(Handles(view)[0], window);
        var panel = new Point(window.Width - 60, from.Y);

        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(60, 0));
        window.MouseMove(panel);
        window.MouseUp(panel, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Marktplatz, session.Incident.MapSketches[0].Points[0]);
        Assert.Equal(Marktplatz, vm.SketchHandles[0].Position);
        window.Close();
    }

    [AvaloniaFact]
    public void A_line_taken_off_elsewhere_ends_the_drag_of_its_point()
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        var from = Middle(Handles(view)[0], window);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(60, 0));

        session.RemoveMapSketch(session.Incident.MapSketches[0].Id);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(from + new Vector(80, 0));
        window.MouseUp(from + new Vector(80, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Handles(view));
        Assert.Null(vm.ActionError);

        // The next one can be dragged.
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(60, 0));
        window.MouseUp(from + new Vector(60, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(Marktplatz, session.Incident.MapSketches[0].Points[0]);
        window.Close();
    }

    [AvaloniaFact]
    public void The_cards_lie_above_the_legend_and_below_the_maps_tools()
    {
        var (window, view, vm, _) = Show(phone: true);
        using var map = vm;
        var tools = Named<WrapPanel>(view, "MapButtons");
        var layers = tools.GetVisualParent()?.GetVisualChildren().OfType<Control>().OrderBy(c => c.ZIndex).ToList() ?? [];

        var cards = layers.FindIndex(c => c.IsVisualAncestorOf(Named<Border>(view, "SketchCard")));
        Assert.InRange(cards, layers.IndexOf(Named<Border>(view, "WaterLegend")) + 1, layers.IndexOf(tools) - 1);
        window.Close();
    }

    [AvaloniaFact]
    public void A_handle_is_large_enough_for_a_finger()
    {
        var (window, view, vm, session) = Show(phone: true, "touch");
        using var map = vm;
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();
        Save(window, "karte-linien-punkte-telefon.png");

        Assert.All(Handles(view), h => Assert.True(h.Bounds.Width >= 48 && h.Bounds.Height >= 48, $"{h.Bounds.Size}"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("riegelstellung", true, false, false)]
    [InlineData("rettungsweg", false, true, false)]
    [InlineData("rettungsweg", false, true, true)]
    [InlineData("gefahrenbereich", false, false, false)]
    [InlineData("gibt-es-noch-nicht", false, false, false)]
    public void The_card_offers_what_fits_the_kind(string key, bool sides, bool arrows, bool shown)
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        session.AddMapSketch(key, "Name", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, hasArrows: shown);
        vm.MapTappedCommand.Execute(Marktplatz);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<CheckBox>(view, "PlannedCheckBox").IsEffectivelyVisible);
        Assert.Equal(sides, Named<Button>(view, "SwitchSideButton").IsEffectivelyVisible);
        Assert.Equal(arrows, Named<CheckBox>(view, "ArrowsCheckBox").IsEffectivelyVisible);
        Assert.Equal(shown, Named<Button>(view, "TurnArrowsButton").IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rettungsweg_is_planned_and_gets_arrows_from_its_card(bool phone)
    {
        var (window, view, vm, session) = Show(phone, phone ? ["touch"] : []);
        using var map = vm;
        session.AddMapSketch("rettungsweg", "Rettungsweg", false, [new GeoPoint(48.1764, 11.2540), new GeoPoint(48.1770, 11.2600)]);
        vm.MapTappedCommand.Execute(new GeoPoint(48.1770, 11.2600));
        Dispatcher.UIThread.RunJobs();

        Tap(window, Middle(Named<CheckBox>(view, "PlannedCheckBox"), window));
        Tap(window, Middle(Named<CheckBox>(view, "ArrowsCheckBox"), window));
        Tap(window, Middle(Named<Button>(view, "TurnArrowsButton"), window));
        Save(window, phone ? "karte-linien-geplant-telefon.png" : "karte-linien-geplant.png");

        var sketch = session.Incident.MapSketches[0];
        Assert.Equal((true, true, true), (sketch.IsPlanned, sketch.HasArrows, sketch.IsReversed));
        Assert.True(Named<CheckBox>(view, "PlannedCheckBox").IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void The_card_with_the_most_switches_fits_a_phone_at_200_percent_text()
    {
        TypeScale.Apply(Assert.IsAssignableFrom<Application>(Application.Current), 2.0);
        try
        {
            var (window, view, vm, session) = Show(phone: true, "touch", "large-text");
            using var map = vm;
            session.AddMapSketch("rettungsweg", "Rettungsweg, Evakuierungsstrecke", false, [Marktplatz, new GeoPoint(48.1770, 11.2600)]);
            session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, isPlanned: true, hasArrows: true);
            vm.MapTappedCommand.Execute(Marktplatz);
            Dispatcher.UIThread.RunJobs();
            Save(window, "karte-linien-geplant-telefon-200.png");

            AssertInside(Named<Border>(view, "SketchCard"), Named<Grid>(view, "MapArea"));
            window.Close();
        }
        finally
        {
            TypeScale.Apply(Assert.IsAssignableFrom<Application>(Application.Current), 1.0);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_kind_is_offered_with_a_sample_of_it(bool phone)
    {
        var (window, view, vm, _) = Show(phone);
        using var map = vm;
        Assert.False(Named<ScrollViewer>(view, "SketchScroll").IsVisible);

        Unfold(view);

        var swatches = view.GetVisualDescendants().OfType<SketchSwatch>().ToList();
        Assert.Equal(SketchCatalogue.All, swatches.Select(s => s.Definition));

        // Three kinds begin with "Grenze": a name cut to its first line would not tell them apart.
        Assert.All(swatches.Select(s => Assert.IsAssignableFrom<Button>(s.FindAncestorOfType<Button>())), b =>
        {
            var name = b.GetVisualDescendants().OfType<TextBlock>().Single();
            var width = name.Bounds.Width;
            name.Measure(new Size(width + name.Margin.Left, double.PositiveInfinity));
            var room = b.Bounds.Height - b.Padding.Top - b.Padding.Bottom - b.BorderThickness.Top - b.BorderThickness.Bottom;
            Assert.True(room >= name.DesiredSize.Height - 0.5, $"\"{name.Text}\" is {name.DesiredSize.Height} high in {room}");
        });
        Save(window, phone ? "karte-linien-auswahl-telefon.png" : "karte-linien-auswahl.png");
        window.Close();
    }

    [AvaloniaFact]
    public void The_unfolded_sections_of_the_panel_never_cover_each_other()
    {
        var (window, view, vm, _) = Show();
        using var map = vm;

        // About what the workspace leaves the Lagekarte in a window 1030 px high.
        window.Height = 575;
        Unfold(view);
        Save(window, "karte-linien-niedrig.png");

        var scroll = Named<ScrollViewer>(view, "UnitPanelScroll");
        string[] names = ["PlaceEinsatzortButton", "NoUnitsHint", "SketchToggle", "SketchScroll", "SignToggle", "SignScroll", "OverlayToggle"];
        var sections = names.Select(name => view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name)).ToList();
        foreach (var (upper, lower) in sections.Zip(sections.Skip(1)))
        {
            var end = upper.TranslatePoint(new Point(0, upper.Bounds.Height), scroll)?.Y ?? 0;
            var start = lower.TranslatePoint(default, scroll)?.Y ?? 0;
            Assert.True(end <= start + 0.5, $"{upper.Name} ends at {end}, {lower.Name} starts at {start}");
        }

        // What does not fit is reached by scrolling the panel.
        sections[^1].BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Save(window, "karte-linien-niedrig-unten.png");
        var foot = sections[^1].TranslatePoint(new Point(0, sections[^1].Bounds.Height), scroll)?.Y ?? 0;
        Assert.InRange(foot, 0, scroll.Bounds.Height + 0.5);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 40)]
    public void The_Lage_is_drawn_with_lines_and_areas_on_the_map(bool night, double turn)
    {
        var (window, view, vm, session) = Show();
        using var map = vm;
        vm.IsNightMap = night;
        session.SetIncidentLocation(Marktplatz);
        Draw(session, "ueberschwemmtes-gebiet-flaeche", null, (48.1772, 11.2520), (48.1778, 11.2535), (48.1770, 11.2562), (48.1764, 11.2540));
        Draw(session, "gefahrenbereich", null, (48.1790, 11.2562), (48.1793, 11.2578), (48.1784, 11.2582), (48.1782, 11.2564));
        Draw(session, "kontamination", null, (48.1776, 11.2574), (48.1779, 11.2588), (48.1770, 11.2590), (48.1769, 11.2576));
        Draw(session, "riegelstellung", null, (48.1796, 11.2560), (48.1797, 11.2584), (48.1787, 11.2590));
        Draw(session, "grenze-einsatzabschnitt", "Nord", (48.1782, 11.2515), (48.1782, 11.2550), (48.1801, 11.2556));
        Draw(session, "rettungsweg", null, (48.1786, 11.2556), (48.1775, 11.2566), (48.1766, 11.2568));
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17, turn));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(6, Named<MapCanvasControl>(view, "Map").Overlays?.Count(o => o.Sketch is not null));
        Save(window, night ? "karte-linien-nacht.png" : turn > 0 ? "karte-linien-gedreht.png" : "karte-linien.png");
        window.Close();
    }

    private static void Draw(LocalIncidentSession session, string key, string? label, params (double Lat, double Lon)[] points)
    {
        var kind = Assert.IsType<SketchDefinition>(SketchCatalogue.Find(key));
        session.AddMapSketch(kind.Key, kind.Name, kind.IsArea, [.. points.Select(p => new GeoPoint(p.Lat, p.Lon))]);
        session.ChangeMapSketchAsync(session.Incident.MapSketches[^1].Id, label: label);
    }

    private static void Unfold(LagekarteView view)
    {
        Named<Button>(view, "SketchToggle").Command?.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Pick(LagekarteView view, string kind)
    {
        Unfold(view);
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == $"{kind} zeichnen");
        button.Command?.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static List<Panel> Handles(LagekarteView view) =>
        [.. Named<ItemsControl>(view, "SketchHandles").GetVisualDescendants().OfType<Panel>().Where(p => p.Classes.Contains("sketch-handle"))];

    private static Point OnMap(LagekarteView view, Window window, double x, double y)
    {
        var map = Named<MapCanvasControl>(view, "Map");
        return map.TranslatePoint(new Point(map.Bounds.Width * x, map.Bounds.Height * y), window) ?? default;
    }

    private static Point Middle(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window) ?? default;

    private static void Tap(Window window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertInside(Control inner, Control outer)
    {
        var at = inner.TranslatePoint(default, outer) ?? default;
        var box = new Rect(at, inner.Bounds.Size);
        Assert.True(new Rect(outer.Bounds.Size).Inflate(0.5).Contains(box), $"{inner.Name} {box} leaves {outer.Name} {outer.Bounds.Size}");
        Assert.All(inner.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible), b =>
            Assert.True(new Rect(inner.Bounds.Size).Contains(new Rect(b.TranslatePoint(default, inner) ?? default, b.Bounds.Size)), $"{b.Content} is cut"));
    }

    private static T Named<T>(Visual root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Save(Window window, string name)
    {
        var dir = Path.Join(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        frame.SavePng(Path.Join(dir, name));
    }

    private (Window Window, LagekarteView View, LagekarteViewModel Vm, LocalIncidentSession Session) Show(bool phone = false, params string[] classes)
    {
        var root = Path.Join(_dir, "regions");
        FictionalRegionPack.Install(root);
        var session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(),
            new SessionOperator(AnonymizedExampleData.OperatorSurname, "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new LagekarteViewModel(session, () => { }, new RegionPackLibrary(_http, root), clock: new FixedClock());
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 16));
        var view = new LagekarteView { DataContext = vm };
        var workspace = new Panel { Name = "WorkspaceRoot", Children = { view } };
        workspace.Classes.Set("narrow", phone);
        vm.IsNarrow = phone;
        var window = new Window { Content = workspace, Width = phone ? 412 : 1280, Height = phone ? 900 : 800 };
        window.Classes.AddRange(classes);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, vm, session);
    }
}
