using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Weather;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

public sealed class LagekarteRenderTests : IDisposable
{
    private static readonly GeoPoint Marktplatz = new(48.1785, 11.2555);

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [AvaloniaFact]
    public void The_map_shows_the_Einsatzort_and_the_placed_units_and_lists_every_unit()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        session.PlaceForceUnit(session.Incident.Forces[0].Id, new GeoPoint(48.1792, 11.2541));
        session.PlaceForceUnit(session.Incident.Forces[1].Id, new GeoPoint(48.1779, 11.2572));
        vm.CenterOnEinsatzortCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var panel = Pins(view);
        Assert.Equal(3, panel.Children.Count);
        Assert.Equal(3, view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "UnitList").ItemCount);
        Assert.False(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NoMapBanner").IsVisible);
        var layer = Assert.Single(Assert.IsType<Persistence.Map.CombinedMapTileSource>(vm.Map.TileSource).Layers);
        Assert.IsType<Persistence.Map.Vector.PmTilesFileSource>(layer);

        // The PR screenshot.
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte.png"));
    }

    [AvaloniaFact]
    public void A_turned_map_keeps_its_marks_on_their_spots_and_offers_the_way_back_to_north()
    {
        var (window, view, vm, session) = Show();
        WaitForWaterPoints(vm);
        session.SetIncidentLocation(Marktplatz);
        var unitAt = new GeoPoint(48.1792, 11.2541);
        session.PlaceForceUnit(session.Incident.Forces[0].Id, unitAt);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();
        var north = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FaceNorthButton");
        Assert.False(north.IsVisible);

        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17, 30));
        Dispatcher.UIThread.RunJobs();

        // The unit's mark sits where the turned map puts its position, and stays upright.
        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var panel = Pins(view);
        var expected = MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, unitAt, 30);
        var unit = panel.Children.Single(c => MapMarkerPanel.GetPosition(c) == unitAt);

        // Within a pixel: layout rounds the mark's position to whole pixels.
        Assert.True(Math.Abs(expected.X - unit.Bounds.Center.X) <= 1, $"x {unit.Bounds.Center.X}, expected {expected.X}");
        Assert.True(Math.Abs(expected.Y - unit.Bounds.Center.Y) <= 1, $"y {unit.Bounds.Center.Y}, expected {expected.Y}");
        Assert.Null(unit.RenderTransform);
        Assert.True(north.IsVisible);

        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(Shots(), "fuehrung-karte-gedreht.png"));
        }

        north.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, vm.Map.Rotation, precision: 9);
        Assert.False(north.IsVisible);
    }

    [AvaloniaFact]
    public void Close_up_the_packs_hydranten_are_drawn_and_the_note_says_they_are_from_OSM()
    {
        var (window, view, vm, _) = Show();
        WaitForWaterPoints(vm);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(5, view.GetVisualDescendants().OfType<MapCanvasControl>().Single().WaterPoints?.Count);
        Assert.True(view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "WaterPointsToggle").IsVisible);
        var note = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "WaterPointsNote");
        Assert.True(note.IsVisible);
        Assert.Equal("Hydranten aus OpenStreetMap – nicht amtlich.", note.Text);

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-hydranten.png"));
    }

    [AvaloniaFact]
    public void The_night_map_button_draws_the_map_and_its_key_dark()
    {
        var (window, view, vm, _) = Show();
        WaitForWaterPoints(vm);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();
        var toggle = view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "NightMapToggle");
        var legend = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WaterLegend");
        Assert.True(toggle.IsVisible);
        Assert.Equal(Avalonia.Media.Color.Parse("#E6FFFFFF"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(legend.Background).Color);

        window.MouseDown(MiddleOf(toggle, window), MouseButton.Left);
        window.MouseUp(MiddleOf(toggle, window), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.IsNightMap);
        Assert.True(view.GetVisualDescendants().OfType<MapCanvasControl>().Single().IsNight);
        Assert.Equal(Avalonia.Media.Color.Parse("#E61E2023"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(legend.Background).Color);

        // The PR screenshot.
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-nacht.png"));
    }

    // Without a Kartenpaket the map still takes marks on its plain background, which has a night colour too.
    [AvaloniaFact]
    public void Without_a_map_pack_the_night_map_button_is_still_offered()
    {
        var vm = new LagekarteViewModel(NewSession(), () => { });
        var view = new LagekarteView { DataContext = vm };
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.HasNoMap);
        Assert.True(view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "NightMapToggle").IsVisible);
    }

    [AvaloniaFact]
    public void Clicking_a_hydrant_opens_its_card_and_the_legend_explains_the_symbols()
    {
        var (window, view, vm, session) = Show();
        WaitForWaterPoints(vm);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();
        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var water = vm.WaterPoints;
        Assert.NotNull(water);
        var hydrant = water.First(w => w.Label == "ÜH 150");
        var at = map.TranslatePoint(MapDrawing.ToScreen(vm.Map.Center, vm.Map.Zoom, map.Bounds.Size, hydrant.Position), window)
            ?? throw new InvalidOperationException("Not in the window.");

        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(hydrant, vm.SelectedWaterPoint);
        Assert.Same(hydrant, map.SelectedWaterPoint);
        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WaterPointCard").IsVisible);
        Assert.Equal(4, view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "WaterPointDetails").ItemCount);
        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WaterLegend").IsVisible);
        Assert.Null(session.Incident.Location);

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-hydrant-karte.png"));
    }

    [AvaloniaFact]
    public async Task Searching_an_address_and_clicking_the_hit_marks_the_Einsatzort_there()
    {
        var (window, view, vm, session) = Show();
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AddressQueryBox");
        box.Text = "Musterstr 1";
        await vm.SearchAddressCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var list = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "AddressHitList");
        Assert.Equal(3, list.ItemCount);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(Shots(), "fuehrung-karte-adresse.png"));
        }

        var first = list.GetVisualDescendants().OfType<Button>().First();
        Assert.Equal("Musterstraße 1, 82256 Musterstadt", Avalonia.Automation.AutomationProperties.GetName(first));
        var at = MiddleOf(first, window);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(FictionalRegionPack.Musterstrasse1, session.Incident.Location);
        Assert.Equal(0, list.ItemCount);
    }

    [AvaloniaFact]
    public void Picking_a_unit_and_clicking_the_map_puts_it_there()
    {
        var (window, view, vm, session) = Show();
        vm.PlaceUnitCommand.Execute(vm.Units[0]);
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PlacingBanner").IsVisible);

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var middle = MiddleOf(map, window);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);

        var placed = session.Incident.Forces.Single(u => u.Id == vm.Units[0].UnitId).Position;
        Assert.NotNull(placed);
        Assert.Equal(vm.Map.Center.Latitude, placed.Latitude, precision: 5);
        Assert.Equal(vm.Map.Center.Longitude, placed.Longitude, precision: 5);
        Assert.False(vm.IsPlacing);
    }

    [AvaloniaFact]
    public void A_click_without_a_pick_places_nothing_and_a_drag_only_pans()
    {
        var (window, view, vm, session) = Show();
        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var middle = MiddleOf(map, window);
        var before = vm.Map.Center;

        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        vm.PlaceEinsatzortCommand.Execute(null);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseMove(new Point(middle.X + 60, middle.Y), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(middle.X + 60, middle.Y), MouseButton.Left);

        Assert.Null(session.Incident.Location);
        Assert.True(vm.IsPlacing);
        Assert.True(vm.Map.Center.Longitude < before.Longitude);
    }

    [AvaloniaFact]
    public void Dragging_a_mark_moves_the_unit_and_letting_go_stores_it()
    {
        var (window, view, vm, session) = Show();
        var unitId = session.Incident.Forces[0].Id;
        session.PlaceForceUnit(unitId, Marktplatz);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 16));
        Dispatcher.UIThread.RunJobs();

        var mark = Pins(view).Children.Single();
        var start = MiddleOf(mark, window);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(new Point(start.X + 40, start.Y), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(start.X + 80, start.Y), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(start.X + 80, start.Y), MouseButton.Left);

        var moved = session.Incident.Forces.Single(u => u.Id == unitId).Position;
        Assert.NotNull(moved);
        Assert.True(moved.Longitude > Marktplatz.Longitude);
        Assert.Equal(Marktplatz.Latitude, moved.Latitude, precision: 4);
        Assert.Equal(Marktplatz, vm.Map.Center);
    }

    // #885: the Einsatzstelle is a pin with "ESt" in its head, the tip on the spot itself.
    [AvaloniaFact]
    public void The_Einsatzort_is_a_pin_with_ESt_in_its_head_and_its_tip_on_the_spot()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var at = MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, Marktplatz, 0);
        var pin = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "EinsatzortPin" && p.IsEffectivelyVisible);
        var text = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "EinsatzortText" && t.IsEffectivelyVisible);
        var shape = pin.Data!.Bounds;
        var tip = pin.TranslatePoint(new Point(shape.Center.X, shape.Bottom), map)!.Value;
        var head = text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), map)!.Value;

        Assert.True(pin.IsEffectivelyVisible);
        Assert.Equal("ESt", text.Text);
        Assert.True(Math.Abs(at.X - tip.X) <= 1 && Math.Abs(at.Y - tip.Y) <= 1, $"tip at {tip}, expected {at}");
        Assert.True(head.Y < at.Y - 20, $"head at {head}, expected well above {at}");
        Assert.Equal("Einsatzort", Avalonia.Automation.AutomationProperties.GetName(Pins(view).Children.Single().GetVisualDescendants().OfType<Panel>().First()));

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-est.png"));
    }

    // #885: units crowding the Einsatzstelle get their signs placed clear of the ESt pin's head.
    [AvaloniaFact]
    public void Signs_crowding_the_Einsatzort_keep_clear_of_the_ESt_pin_s_head()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        foreach (var unit in session.Incident.Forces.ToList())
        {
            session.PlaceForceUnit(unit.Id, Marktplatz);
        }

        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var pin = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "EinsatzortPin" && p.IsEffectivelyVisible);
        var pinBox = new Rect(pin.TranslatePoint(default, map)!.Value, pin.Bounds.Size);
        var signs = view.GetVisualDescendants().OfType<TacticalSignControl>().ToList();

        Assert.Equal(3, signs.Count);
        var signsPanel = Assert.IsType<MapMarkerPanel>(view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Signs").ItemsPanelRoot);
        Assert.Equal(Marktplatz, signsPanel.KeepClearEinsatzort);
        Assert.All(signs, sign =>
        {
            var signBox = new Rect(sign.TranslatePoint(default, map)!.Value, sign.Bounds.Size);
            Assert.False(pinBox.Intersects(signBox), $"{sign.Title} at {signBox} covers the ESt pin {pinBox}");
        });

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-est-zeichen.png"));
    }

    // #885: the pin is grabbed by its head, well above the spot; the tip moves with the hand, not to it.
    [AvaloniaFact]
    public void Dragging_the_ESt_pin_by_its_head_moves_its_tip_as_far_as_the_hand()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var text = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "EinsatzortText" && t.IsEffectivelyVisible);
        var start = MiddleOf(text, window);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(new Point(start.X + 40, start.Y), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(start.X + 80, start.Y), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(start.X + 80, start.Y), MouseButton.Left);

        var moved = session.Incident.Location;
        Assert.NotNull(moved);
        var before = MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, Marktplatz, 0);
        var after = MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, moved, 0);
        Assert.True(Math.Abs(after.X - before.X - 80) <= 1 && Math.Abs(after.Y - before.Y) <= 1, $"tip moved from {before} to {after}, expected 80 px right");
    }

    [AvaloniaFact]
    public void Fuehrung_has_a_LAGEKARTE_tab_that_shows_the_Lagekarte()
    {
        var session = NewSession();
        var workspace = new IncidentWorkspaceViewModel(
            session, new FixedClock(), new NoopTicker(), MasterDataSet.Empty, new FakeDialogs(), new NoopAlarmService(), new NoopIncidentHostController());
        var view = new LeadershipTabsView { DataContext = workspace.LeadershipTabs };
        var window = new Window { Content = view, Width = 1280, Height = 800 };
        window.Show();
        workspace.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.MapTab;
        Dispatcher.UIThread.RunJobs();

        var tab = view.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "MapTab");
        Assert.Equal("LAGEKARTE", tab.Header);
        Assert.Equal("Lagekarte", Avalonia.Automation.AutomationProperties.GetName(tab));
        Assert.Single(view.GetVisualDescendants().OfType<LagekarteView>());
        Assert.Same(workspace.Lagekarte, workspace.LeadershipTabs.Map);
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(Shots(), "fuehrung-lagekarte-tab.png"));
        }

        workspace.Dispose();
    }

    // #965: the X beside a placed Fahrzeug opens the workspace's confirm overlay; only ENTFERNEN
    // takes the unit off the map.
    [AvaloniaFact]
    public void Taking_a_Fahrzeug_off_the_map_asks_first_in_the_workspace()
    {
        var root = Path.Join(_dir, "regions");
        FictionalRegionPack.Install(root);
        var session = NewSession();
        session.AddForceUnit("FF Musterstadt", 9, "Florian Musterstadt 40/1", "Im Einsatz", officerCount: 1, vehicleType: "HLF");
        session.AddForceUnit("FF Musterstadt", 3, "Florian Musterstadt 11/1", "Im Einsatz", officerCount: 1, vehicleType: "ELW 1");
        session.SetIncidentLocation(Marktplatz);
        var unitAt = new GeoPoint(48.1792, 11.2541);
        session.PlaceForceUnit(session.Incident.Forces[0].Id, unitAt);
        session.PlaceForceUnit(session.Incident.Forces[1].Id, new GeoPoint(48.1779, 11.2572));
        using var workspace = new IncidentWorkspaceViewModel(
            session,
            new FixedClock(),
            new NoopTicker(),
            MasterDataSet.Empty,
            new FakeDialogs(),
            new NoopAlarmService(),
            new NoopIncidentHostController(),
            mapPacks: new RegionPackLibrary(_http, root));
        var window = new Window { Content = new IncidentWorkspaceView { DataContext = workspace }, Width = 1920, Height = 1032 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        WorkspaceRenderHelper.SelectTab(window, "LAGEKARTE");
        workspace.Lagekarte.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var remove = window.GetVisualDescendants().OfType<Button>().First(b =>
            b.IsEffectivelyVisible
            && Avalonia.Automation.AutomationProperties.GetName(b) == "Von der Karte nehmen"
            && b.DataContext is LagekarteUnitRow { Title: "Florian Musterstadt 40/1" });
        window.MouseDown(MiddleOf(remove, window), MouseButton.Left);
        window.MouseUp(MiddleOf(remove, window), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // The overlay is open and the unit still stands where it was.
        var confirm = workspace.PendingConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Fahrzeug von der Karte nehmen?", confirm.Title);
        Assert.Equal("„Florian Musterstadt 40/1“ wird von der Lagekarte genommen. Fortfahren?", confirm.Message);
        Assert.Equal(unitAt, session.Incident.Forces[0].Position);
        Assert.Single(window.GetVisualDescendants().OfType<ConfirmDialogView>());

        // The PR screenshot.
        using (var frame = window.CaptureRenderedFrame()!)
        {
            frame.SavePng(Path.Join(Shots(), "fuehrung-karte-fahrzeug-entfernen.png"));
        }

        confirm.ConfirmCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(workspace.PendingConfirm);
        Assert.Null(session.Incident.Forces[0].Position);
        Assert.NotNull(session.Incident.Forces[1].Position);
    }

    private (Window Window, LagekarteView View, LagekarteViewModel Vm, LocalIncidentSession Session) Show(IWeatherSource? weather = null, bool narrow = false)
    {
        var root = Path.Join(_dir, "regions");
        FictionalRegionPack.Install(root);
        var session = NewSession();
        session.AddForceUnit("FF Musterstadt", 9, "Florian Musterstadt 40/1", "Im Einsatz", officerCount: 1, vehicleType: "HLF");
        session.AddForceUnit("FF Musterstadt", 3, "Florian Musterstadt 11/1", "Im Einsatz", officerCount: 1, vehicleType: "ELW 1");
        session.AddForceUnit("FF Musterdorf", 9, "Florian Musterdorf 42/1", "Auf Anfahrt", officerCount: 1);
        var vm = new LagekarteViewModel(session, () => { }, new RegionPackLibrary(_http, root), weather: weather, clock: new FixedClock { Now = new(2026, 11, 5, 22, 15, 0, TimeSpan.FromHours(1)) });
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 16));
        var view = new LagekarteView { DataContext = vm };

        // A phone lays out off the workspace's "narrow" class, as IncidentWorkspaceView sets it.
        var workspace = new Panel { Name = "WorkspaceRoot", Children = { view } };
        workspace.Classes.Set("narrow", narrow);
        var window = new Window { Content = workspace, Width = narrow ? 412 : 1280, Height = narrow ? 900 : 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, vm, session);
    }

    [AvaloniaFact]
    public async Task Loading_the_weather_draws_the_wind_downwind_from_the_Einsatzort_and_lists_the_warning()
    {
        var weather = new CannedWeather(new WeatherReading(
            new DateTimeOffset(2026, 11, 5, 21, 10, 0, TimeSpan.Zero),
            "Maisach-Galgen",
            4576,
            250,
            24.1,
            47.5,
            6.3,
            "rain",
            1.2,
            [new WeatherAlert("STURMBÖEN", "Amtliche WARNUNG vor STURMBÖEN", WeatherAlertSeverity.Severe, null, new DateTimeOffset(2026, 11, 6, 3, 0, 0, TimeSpan.Zero))]));
        var (window, view, vm, session) = Show(weather);
        session.SetIncidentLocation(Marktplatz);
        session.PlaceForceUnit(session.Incident.Forces[0].Id, new GeoPoint(48.1792, 11.2541));
        vm.CenterOnEinsatzortCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WeatherButton");
        Assert.True(button.IsVisible);
        Assert.Equal("Wetter laden", Avalonia.Automation.AutomationProperties.GetName(button));
        await vm.Weather.LoadCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Marktplatz, Assert.Single(weather.Asked));
        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WeatherCard").IsVisible);
        Assert.Equal("Wind aus West (250°) · 24 km/h · Böen 48 km/h", view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "WeatherWindText").Text);
        Assert.Equal(1, view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "WeatherAlerts").ItemCount);

        // The arrow is centred on the Einsatzort and points downwind: from 250° the wind blows to 70°.
        var arrow = view.GetVisualDescendants().OfType<WindArrow>().Single();
        Assert.True(arrow.IsEffectivelyVisible);
        Assert.Equal(70, arrow.Angle, precision: 6);
        var spot = MiddleOf(Pins(view).Children[0], window);
        var centre = MiddleOf(arrow, window);
        Assert.True(Math.Abs(spot.X - centre.X) <= 1.0 && Math.Abs(spot.Y - centre.Y) <= 1.0, $"arrow at {centre}, Einsatzort at {spot}");

        // The PR screenshot.
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-wetter.png"));
    }

    [AvaloniaFact]
    public void Without_an_Einsatzort_the_weather_button_waits_for_one()
    {
        var (_, view, vm, _) = Show(new CannedWeather(null));

        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WeatherButton");
        Assert.True(button.IsVisible);
        Assert.False(button.IsEffectivelyEnabled);
        Assert.Equal("Wetter: erst den Einsatzort setzen", ToolTip.GetTip(button));
        Assert.False(view.GetVisualDescendants().OfType<WindArrow>().Single().IsEffectivelyVisible);
        Assert.False(vm.Weather.HasReading);
    }

    [AvaloniaFact]
    public void A_device_without_a_weather_source_shows_no_weather_button()
    {
        var (_, view, _, _) = Show();

        Assert.False(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "WeatherButton").IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(false, 340, 240)]
    [InlineData(true, 220, 140)]
    public async Task Many_warnings_scroll_and_the_card_narrows_on_a_phone(bool narrow, double cardMaxWidth, double alertsMaxHeight)
    {
        var alerts = Enumerable.Range(1, 12)
            .Select(i => new WeatherAlert($"WARNUNG {i}", $"Amtliche WARNUNG vor STURMBÖEN, Nummer {i}", WeatherAlertSeverity.Severe, null, null))
            .ToList();
        var reading = new WeatherReading(
            new DateTimeOffset(2026, 11, 5, 21, 10, 0, TimeSpan.Zero), "Maisach-Galgen", 4576, 250, 24.1, 47.5, 6.3, "rain", 1.2, alerts);
        var (window, view, vm, session) = Show(new CannedWeather(reading), narrow);
        session.SetIncidentLocation(Marktplatz);
        await vm.Weather.LoadCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "WeatherAlertsScroll");
        Assert.True(scroll.Bounds.Height <= alertsMaxHeight + 0.5, $"warnings {scroll.Bounds.Height} px high");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "twelve warnings should need scrolling");
        var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "WeatherCard");
        Assert.True(card.Bounds.Width <= cardMaxWidth + 0.5, $"card {card.Bounds.Width} px wide");

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), narrow ? "fuehrung-karte-wetter-schmal.png" : "fuehrung-karte-wetter-warnungen.png"));
    }

    private sealed class CannedWeather(WeatherReading? reading) : IWeatherSource
    {
        public List<GeoPoint> Asked { get; } = [];

        public Task<WeatherReading> LoadAsync(GeoPoint at, CancellationToken cancellationToken = default)
        {
            Asked.Add(at);
            return reading is null ? Task.FromException<WeatherReading>(new WeatherException("Wetterdienst nicht erreichbar. Internetverbindung prüfen.")) : Task.FromResult(reading);
        }
    }

    [AvaloniaFact]
    public void A_unit_s_pin_sits_on_its_spot_and_its_sign_stands_at_the_offset_tied_back_by_a_strich()
    {
        var (_, view, vm, session) = Show();
        var unitId = session.Incident.Forces[0].Id;
        session.PlaceForceUnit(unitId, Marktplatz);
        session.MoveForceUnitLabel(unitId, new LabelOffset(-120, 40));
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var at = MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, Marktplatz, 0);
        var pin = Pins(view).Children.Single();
        Assert.True(Math.Abs(at.X - pin.Bounds.Center.X) <= 1 && Math.Abs(at.Y - pin.Bounds.Center.Y) <= 1, $"pin at {pin.Bounds.Center}, expected {at}");

        var sign = Assert.Single(view.GetVisualDescendants().OfType<TacticalSignControl>());
        var anchor = sign.TranslatePoint(TacticalSignControl.SymbolCenter, map)!.Value;
        Assert.True(Math.Abs(at.X - 120 - anchor.X) <= 1 && Math.Abs(at.Y + 40 - anchor.Y) <= 1, $"sign at {anchor}, expected {at} + (-120, 40)");
        Assert.Equal("HLF", sign.VehicleType);
        Assert.Equal("Florian Musterstadt 40/1", sign.Title);
        Assert.Equal(new LabelOffset(-120, 40), MapMarkerPanel.GetResolvedOffset(sign));
        Assert.Equal("Florian Musterstadt 40/1: taktisches Zeichen", Avalonia.Automation.AutomationProperties.GetName(sign));
        Assert.Equal("Florian Musterstadt 40/1: Standort", Avalonia.Automation.AutomationProperties.GetName(pin.GetVisualDescendants().OfType<Panel>().First()));
    }

    [AvaloniaFact]
    public void A_Bereitstellungsraum_of_the_Organisation_stands_on_the_map_as_its_sign_and_follows_a_rename()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        session.PlaceForceUnit(session.Incident.Forces[0].Id, new GeoPoint(48.1792, 11.2541));
        session.AddCommandNode(Domain.Leadership.CommandNodeKind.Bereitstellung, "BR Nord", standort: "Parkplatz Sportplatz");
        session.AddCommandNode(Domain.Leadership.CommandNodeKind.Bereitstellung, "BR Süd");
        var nodeId = session.Incident.CommandNodes[0].Id;
        session.PlaceCommandNode(nodeId, new GeoPoint(48.1801, 11.2533));
        vm.CenterOnEinsatzortCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, Pins(view).Children.Count);
        var list = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "BereitstellungList");
        Assert.Equal(2, list.ItemCount);
        Assert.False(view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "NoBereitstellungenHint").IsVisible);
        var sign = view.GetVisualDescendants().OfType<TacticalSignControl>().Single(s => s.IsBereitstellungsraum);
        Assert.Equal("BR Nord", sign.Title);
        Assert.Equal("Bereitstellungsraum BR Nord: taktisches Zeichen", Avalonia.Automation.AutomationProperties.GetName(sign));
        Assert.Contains(
            view.GetVisualDescendants().OfType<Button>(),
            b => b.Name == "PlaceBereitstellungButton" && Avalonia.Automation.AutomationProperties.GetName(b) == "BR Süd auf Karte setzen");

        // The PR screenshot.
        using (var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame."))
        {
            frame.SavePng(Path.Join(Shots(), "lagekarte-bereitstellungsraum.png"));
        }

        session.UpdateCommandNode(nodeId, "BR Sportplatz", null, "Parkplatz Sportplatz", null, null, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("BR Sportplatz", view.GetVisualDescendants().OfType<TacticalSignControl>().Single(s => s.IsBereitstellungsraum).Title);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Many_Bereitstellungsraeume_scroll_and_leave_the_unit_list_its_room(bool narrow)
    {
        var (window, view, _, session) = Show(narrow: narrow);
        for (var i = 1; i <= 10; i++)
        {
            session.AddCommandNode(Domain.Leadership.CommandNodeKind.Bereitstellung, $"BR {i}", standort: $"Parkplatz {i}");
        }

        Dispatcher.UIThread.RunJobs();

        // The PR screenshot.
        using (var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame."))
        {
            frame.SavePng(Path.Join(Shots(), narrow ? "lagekarte-bereitstellungsraeume-schmal.png" : "lagekarte-bereitstellungsraeume-viele.png"));
        }

        var units = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "UnitList");
        var unitScroll = units.FindAncestorOfType<ScrollViewer>() ?? throw new InvalidOperationException("No unit scroll.");
        Assert.True(unitScroll.Bounds.Height >= 40, $"unit list {unitScroll.Bounds.Height} px tall");
        var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "BereitstellungScroll");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 1, $"extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}");
    }

    [AvaloniaFact]
    public void The_unit_list_shows_the_type_strength_and_status_the_sign_leaves_out()
    {
        var (_, view, _, session) = Show();
        var unit = session.Incident.Forces[0];
        session.UpdateForceUnit(unit.Id, "Status 3", unit.Notes);
        session.PlaceForceUnit(unit.Id, Marktplatz);
        Dispatcher.UIThread.RunJobs();

        var list = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "UnitList");
        string? Shown(string name) =>
            list.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name == name && t.IsEffectivelyVisible && t.DataContext is LagekarteUnitRow row && row.UnitId == unit.Id)
                .Select(t => t.Text).SingleOrDefault();
        Assert.Equal("HLF · 0/1/8/9 · Status 3", Shown("UnitDetail"));

        var sign = Assert.Single(view.GetVisualDescendants().OfType<TacticalSignControl>());

        // Nothing stacked under the sign: it is no taller than the Grundzeichen and its wheels.
        Assert.True(sign.DesiredSize.Height <= TacticalSignControl.BodyHeight + 8, $"sign is {sign.DesiredSize.Height} px tall");
    }

    [AvaloniaFact]
    public void The_Ebenen_sit_folded_under_the_units_and_unfold_on_their_heading()
    {
        var (_, view, _, _) = Show();
        var units = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "UnitList");
        var panel = view.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "OverlayPanel");
        var hint = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "NoOverlaysHint");

        Assert.True(panel.TranslatePoint(default, view)!.Value.Y >= units.TranslatePoint(new Point(0, units.Bounds.Height), view)!.Value.Y);
        Assert.False(hint.IsEffectivelyVisible);

        var toggle = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "OverlayToggle");
        toggle.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(hint.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Dragging_a_sign_moves_only_the_sign_and_letting_go_stores_its_offset()
    {
        var (window, view, vm, session) = Show();
        var unitId = session.Incident.Forces[0].Id;
        session.PlaceForceUnit(unitId, Marktplatz);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 16));
        Dispatcher.UIThread.RunJobs();

        var sign = view.GetVisualDescendants().OfType<TacticalSignControl>().Single();
        var placedAt = MapMarkerPanel.GetResolvedOffset(sign);
        Assert.NotNull(placedAt);
        var start = sign.TranslatePoint(TacticalSignControl.SymbolCenter, window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(new Point(start.X - 40, start.Y + 10), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(start.X - 80, start.Y + 20), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(start.X - 80, start.Y + 20), MouseButton.Left);

        var unit = session.Incident.Forces.Single(u => u.Id == unitId);
        Assert.Equal(Marktplatz, unit.Position);
        Assert.NotNull(unit.LabelOffset);
        Assert.Equal(placedAt.Dx - 80, unit.LabelOffset.Dx, precision: 6);
        Assert.Equal(placedAt.Dy + 20, unit.LabelOffset.Dy, precision: 6);
        Assert.Equal(Marktplatz, vm.Map.Center);
    }

    [AvaloniaFact]
    public void Several_units_read_as_taktische_Zeichen_each_tied_to_its_pin()
    {
        var (window, view, vm, session) = Show();
        session.SetIncidentLocation(Marktplatz);
        var forces = session.Incident.Forces;
        session.PlaceForceUnit(forces[0].Id, new GeoPoint(48.17885, 11.25475));
        session.PlaceForceUnit(forces[1].Id, new GeoPoint(48.17905, 11.25600));
        session.MoveForceUnitLabel(forces[1].Id, new LabelOffset(36, -70));
        session.PlaceForceUnit(forces[2].Id, new GeoPoint(48.17790, 11.25640));
        session.MoveForceUnitLabel(forces[2].Id, new LabelOffset(60, 36));
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, view.GetVisualDescendants().OfType<TacticalSignControl>().Count());
        Assert.Equal(4, Pins(view).Children.Count);

        // The PR screenshot.
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-taktische-zeichen.png"));
    }

    [AvaloniaFact]
    public void Units_placed_close_together_get_signs_that_cover_neither_each_other_nor_any_pin()
    {
        var (window, view, vm, session) = Show();
        session.AddForceUnit("FF Musterstadt", 6, "Florian Musterstadt 19/1", "Im Einsatz", vehicleType: "MTW");
        session.SetIncidentLocation(Marktplatz);
        var forces = session.Incident.Forces;

        // A few metres apart, as vehicles stand along one street: every sign wants the same spot.
        session.PlaceForceUnit(forces[0].Id, new GeoPoint(48.17865, 11.25530));
        session.PlaceForceUnit(forces[1].Id, new GeoPoint(48.17870, 11.25545));
        session.PlaceForceUnit(forces[2].Id, new GeoPoint(48.17862, 11.25560));
        session.PlaceForceUnit(forces[3].Id, new GeoPoint(48.17856, 11.25540));
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Marktplatz, 17));
        Dispatcher.UIThread.RunJobs();

        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var signs = view.GetVisualDescendants().OfType<TacticalSignControl>()
            .Select(s => new Rect(s.TranslatePoint(default, map)!.Value, s.Bounds.Size))
            .ToList();
        var pins = Pins(view).Children
            .Select(c => MapDrawing.ToScreen(Marktplatz, 17, map.Bounds.Size, MapMarkerPanel.GetPosition(c)!, 0))
            .ToList();

        Assert.Equal(4, signs.Count);
        Assert.Equal(5, pins.Count);
        for (var i = 0; i < signs.Count; i++)
        {
            for (var j = i + 1; j < signs.Count; j++)
            {
                Assert.False(signs[i].Intersects(signs[j]), $"signs {i} {signs[i]} and {j} {signs[j]} overlap");
            }

            Assert.All(pins, p => Assert.False(signs[i].Inflate(4).Contains(p), $"sign {i} {signs[i]} covers the pin at {p}"));
        }

        // Each strich runs from its pin to its sign's middle; no two may cross, or which sign
        // belongs to which pin is a guess.
        var striche = view.GetVisualDescendants().OfType<TacticalSignControl>()
            .Select(s => (Pin: Subtract(s.TranslatePoint(TacticalSignControl.SymbolCenter, map)!.Value, MapMarkerPanel.GetResolvedOffset(s)!), Sign: s.TranslatePoint(TacticalSignControl.SymbolCenter, map)!.Value))
            .ToList();
        for (var i = 0; i < striche.Count; i++)
        {
            for (var j = i + 1; j < striche.Count; j++)
            {
                Assert.False(Cross(striche[i].Pin, striche[i].Sign, striche[j].Pin, striche[j].Sign), $"striche {i} and {j} cross");
            }
        }

        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "fuehrung-karte-zeichen-dicht.png"));
    }

    private static Point Subtract(Point p, LabelOffset offset) => new(p.X - offset.Dx, p.Y - offset.Dy);

    private static bool Cross(Point a, Point b, Point c, Point d)
    {
        static double Turn(Point p, Point q, Point r) => ((q.X - p.X) * (r.Y - p.Y)) - ((q.Y - p.Y) * (r.X - p.X));
        return Turn(c, d, a) * Turn(c, d, b) < 0 && Turn(a, b, c) * Turn(a, b, d) < 0;
    }

    private static MapMarkerPanel Pins(LagekarteView view) =>
        Assert.IsType<MapMarkerPanel>(view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Marks").ItemsPanelRoot);

    private static string Shots()
    {
        var shots = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(shots);
        return shots;
    }

    // The pack's water.geojson is read off the UI thread; its result arrives as a dispatcher job.
    private static void WaitForWaterPoints(LagekarteViewModel vm) =>
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                Dispatcher.UIThread.RunJobs();
                return vm.WaterPoints is not null || vm.WaterPointsError is not null;
            },
            TimeSpan.FromSeconds(10)));

    private static Point MiddleOf(Visual visual, Window window) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("Not in the window.");

    private static LocalIncidentSession NewSession() => TestSession.StartNew(
        new FakeStore(),
        new FixedClock(),
        new SessionOperator(AnonymizedExampleData.OperatorSurname, "FFB 12/1"),
        "/x.lagebuch",
        Array.Empty<(string, bool)>(),
        Array.Empty<(string, bool)>());
}
