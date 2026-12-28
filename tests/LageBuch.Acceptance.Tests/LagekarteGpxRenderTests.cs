using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LageBuch.App.Shared.Controls;
using LageBuch.App.Shared.Views;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.MasterData;

namespace LageBuch.Acceptance.Tests;

/// <summary>A Schlauchstrecke imported as GPX: its line and stations on the Lagekarte, and its row under EBENEN.</summary>
public sealed class LagekarteGpxRenderTests : IDisposable
{
    // Made up, around the fictional pack's Marktplatz.
    private const string Strecke = """
        <gpx version="1.1" creator="FwAssist" xmlns="http://www.topografix.com/GPX/1/1">
          <wpt lat="48.1770" lon="11.2600"><ele>521.0</ele><name>Wasserentnahme</name></wpt>
          <wpt lat="48.1785" lon="11.2555"><ele>526.4</ele><name>Verstärkerpumpe 2</name></wpt>
          <wpt lat="48.1800" lon="11.2520"><ele>533.5</ele><name>Wasserabgabe</name></wpt>
          <trk><name>Schlauchstrecke Marktplatz</name><trkseg>
            <trkpt lat="48.1770" lon="11.2600"/><trkpt lat="48.1772" lon="11.2570"/><trkpt lat="48.1785" lon="11.2555"/>
            <trkpt lat="48.1790" lon="11.2530"/><trkpt lat="48.1800" lon="11.2520"/>
          </trkseg></trk>
        </gpx>
        """;

    private static readonly GeoPoint Middle = new(48.1785, 11.2555);
    private static readonly Size MapSize = new(800, 600);

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [AvaloniaFact]
    public void Flags_cover_neither_each_other_nor_a_symbol()
    {
        // Zoomed out until the three stations stand a few pixels apart, and back in.
        foreach (var zoom in Enumerable.Range(11, 7))
        {
            var markers = HoseLineMarkers.LayOut(Shapes(), Middle, zoom, MapSize, 0);
            var flags = markers.Select(m => m.Flag).OfType<Rect>().ToList();

            for (var i = 0; i < flags.Count; i++)
            {
                Assert.DoesNotContain(flags.Skip(i + 1), f => f.Intersects(flags[i]));
                Assert.DoesNotContain(markers, m => flags[i].Contains(m.At));
            }
        }
    }

    [AvaloniaFact]
    public void Close_up_every_station_carries_its_flag_and_one_off_the_screen_is_left_out()
    {
        Assert.Equal(3, HoseLineMarkers.LayOut(Shapes(), Middle, 16, MapSize, 0).Count(m => m.Flag is not null));

        var close = Assert.Single(HoseLineMarkers.LayOut(Shapes(), Middle, 19, MapSize, 0));
        Assert.Equal(HoseLineStationKind.Pump, close.Station.Kind);
        Assert.Equal(400, close.At.X, tolerance: 1);
        Assert.Equal(300, close.At.Y, tolerance: 1);
    }

    [AvaloniaFact]
    public void A_flag_goes_to_a_side_where_it_covers_no_hydrant_and_stays_when_there_is_none()
    {
        var pump = MapDrawing.ToScreen(Middle, 16, MapSize, Middle);
        var right = new Rect(pump.X + 20, pump.Y - 5, 40, 10);
        Rect FlagWith(params Rect[] hydrants) =>
            Assert.NotNull(HoseLineMarkers.LayOut(Shapes(), Middle, 16, MapSize, 0, hydrants).Single(m => m.Station.Kind == HoseLineStationKind.Pump).Flag);

        Assert.True(FlagWith().Left > pump.X);
        Assert.False(FlagWith(right).Intersects(right));
        Assert.True(FlagWith(new Rect(MapSize)).Left > pump.X);
    }

    [AvaloniaFact]
    public void At_the_edge_of_the_map_a_flag_goes_to_the_side_where_it_can_be_read()
    {
        var pump = Shapes().Single(s => s.Station?.Kind == HoseLineStationKind.Pump);
        var at = MapDrawing.ToScreen(Middle, 16, MapSize, Middle);

        // Just wide enough that the pump, in the middle, stands ten pixels from the right edge.
        var center = MapDrawing.ToGeo(Middle, 16, MapSize, at - new Point((MapSize.Width / 2) - 10, 0));
        var marker = Assert.Single(HoseLineMarkers.LayOut([pump], center, 16, MapSize, 0));

        Assert.True(new Rect(MapSize).Contains(Assert.NotNull(marker.Flag)));
        Assert.Null(Assert.Single(HoseLineMarkers.LayOut([pump], Middle, 16, new Size(30, 30), 0)).Flag);
    }

    [AvaloniaFact]
    public void The_room_kept_for_the_Entnahme_holds_the_tip_of_its_drop()
    {
        var intake = Assert.Single(HoseLineMarkers.LayOut([Shapes().Single(s => s.Station?.Kind == HoseLineStationKind.Intake)], new GeoPoint(48.1770, 11.2600), 16, new Size(60, 60), 0));

        Assert.True(intake.Bounds.Contains(intake.At - new Point(0, 18)));
    }

    [AvaloniaFact]
    public async Task An_imported_Schlauchstrecke_stands_on_the_map_with_its_stations_and_figures()
    {
        var (window, view, vm) = await ShowAsync();

        var row = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HoseLineSummaryText");
        Assert.True(row.IsEffectivelyVisible);
        Assert.Equal("733 m · +12,5 m · 1 Verstärkerpumpe", row.Text);

        using (var day = window.CaptureRenderedFrame()!)
        {
            AssertPumpOnTheMap(view, window, day);
            day.SavePng(Path.Join(Shots(), "lagekarte-gpx.png"));
        }

        vm.IsNightMap = true;
        Dispatcher.UIThread.RunJobs();
        using var night = window.CaptureRenderedFrame()!;
        AssertPumpOnTheMap(view, window, night);
        night.SavePng(Path.Join(Shots(), "lagekarte-gpx-nacht.png"));
    }

    [AvaloniaFact]
    public async Task On_a_phone_the_row_wraps_inside_the_panel()
    {
        var (window, view, _) = await ShowAsync(narrow: true);

        var row = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HoseLineSummaryText");
        var left = Assert.NotNull(row.TranslatePoint(default, window)).X;
        Assert.InRange(left + row.Bounds.Width, 0, window.Width);
        using var frame = window.CaptureRenderedFrame()!;
        frame.SavePng(Path.Join(Shots(), "lagekarte-gpx-phone.png"));
    }

    private static void AssertPumpOnTheMap(Visual view, Window window, WriteableBitmap frame)
    {
        var map = view.GetVisualDescendants().OfType<MapCanvasControl>().Single();
        var at = MapDrawing.ToScreen(Assert.IsType<GeoPoint>(map.Center), map.Zoom, map.Bounds.Size, Middle, map.Rotation);
        var spot = Assert.NotNull(map.TranslatePoint(at + new Point(-7, 0), window));

        // Left of the number, inside the disc.
        Assert.Equal(Color.FromRgb(0xFF, 0xB2, 0x3E), PixelAt(frame, (int)spot.X, (int)spot.Y));
    }

    private static IReadOnlyList<OverlayShape> Shapes()
    {
        Assert.True(OverlayGpx.TryParse(Encoding.UTF8.GetBytes(Strecke), out var data, out var error), error);
        return data.Frames[0].Shapes;
    }

    private async Task<(Window Window, LagekarteView View, LagekarteViewModel Vm)> ShowAsync(bool narrow = false)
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
        Assert.True(OverlayGpx.TryParse(Encoding.UTF8.GetBytes(Strecke), out var data, out var error), error);
        await session.AddMapOverlayAsync("strecke.gpx", "application/gpx+xml", Encoding.UTF8.GetBytes(Strecke), data.Summary("Schlauchstrecke Marktplatz"));

        var vm = new LagekarteViewModel(session, () => { }, new RegionPackLibrary(_http, root), clock: new FixedClock());
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                Dispatcher.UIThread.RunJobs();
                return vm.Overlays.Items.All(i => i.CanShow);
            },
            TimeSpan.FromSeconds(10)));
        vm.Overlays.IsExpanded = true;
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(Middle, narrow ? 15 : 16));
        var view = new LagekarteView { DataContext = vm };
        var workspace = new Panel { Name = "WorkspaceRoot", Children = { view } };
        workspace.Classes.Set("narrow", narrow);
        var window = new Window { Content = workspace, Width = narrow ? 412 : 1280, Height = narrow ? 900 : 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, vm);
    }

    private static Color PixelAt(WriteableBitmap frame, int x, int y)
    {
        using var buffer = frame.Lock();
        Assert.Equal(PixelFormat.Rgba8888, buffer.Format);
        var offset = (y * buffer.RowBytes) + (x * 4);
        return Color.FromRgb(
            Marshal.ReadByte(buffer.Address, offset),
            Marshal.ReadByte(buffer.Address, offset + 1),
            Marshal.ReadByte(buffer.Address, offset + 2));
    }

    private static string Shots()
    {
        var shots = Path.Join(Path.GetTempPath(), "lagebuch-shots");
        Directory.CreateDirectory(shots);
        return shots;
    }
}
