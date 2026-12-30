using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using LageBuch.App.Shared.Controls;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Acceptance.Tests;

/// <summary>Lines and areas drawn on the Lagekarte (#1102).</summary>
public sealed class SketchRenderTests
{
    private const int Zoom = 17;
    private const int Width = 600;
    private const int Height = 400;
    private static readonly GeoPoint Middle = new(48.1785, 11.2555);
    private static readonly Size Screen = new(Width, Height);

    private static GeoPoint At(double x, double y, int zoom = Zoom) => MapDrawing.ToGeo(Middle, zoom, Screen, new Point(x, y));

    private static MapSketch Sketch(string key, bool isArea, params (double X, double Y)[] points) =>
        MapSketch.Create(key, SketchCatalogue.Find(key)?.Name ?? key, isArea, [.. points.Select(p => At(p.X, p.Y))], DateTimeOffset.UnixEpoch, "Muster");

    [AvaloniaTheory]
    [InlineData("rettungsweg")]
    [InlineData("riegelstellung")]
    [InlineData("brandausbreitung")]
    [InlineData("grenze-einsatzabschnitt")]
    [InlineData("grenze-untereinsatzabschnitt")]
    [InlineData("grenze-einsatzraum-tel")]
    [InlineData("gibt-es-noch-nicht")]
    public void Every_line_is_drawn_in_its_colour_with_a_white_rim(string key)
    {
        var frame = Render([Sketch(key, false, (100, 200), (500, 200))]);
        var colour = Color.FromUInt32(SketchCatalogue.Find(key)?.StrokeArgb ?? 0xFF606060);

        // Between two marks of every kind, and away from the text in the middle.
        Assert.Equal(colour, frame[108, 200]);
        Assert.Equal(Colors.White, frame[108, 202]);
        Assert.Equal(Colors.White, frame[108, 197]);
    }

    [AvaloniaTheory]
    [InlineData("ueberschwemmtes-gebiet-flaeche")]
    [InlineData("gefahrenbereich")]
    [InlineData("sicherer-bereich")]
    [InlineData("kontamination")]
    public void Every_area_is_tinted_and_lets_the_map_show_through(string key)
    {
        var empty = Render([]);
        var frame = Render([Sketch(key, true, (100, 100), (500, 100), (500, 300), (100, 300))]);

        var stroke = Color.FromUInt32(Assert.IsType<SketchDefinition>(SketchCatalogue.Find(key)).StrokeArgb);
        Assert.Equal(stroke, frame[250, 100]);
        var inside = Enumerable.Range(200, 40).Select(x => frame[x, 200]).ToList();
        Assert.All(inside, c => Assert.NotEqual(empty[200, 200], c));
        Assert.Contains(inside, c => c != stroke);
        Assert.Equal(empty[50, 50], frame[50, 50]);
    }

    [AvaloniaFact]
    public void Only_Kontamination_is_hatched()
    {
        (double, double)[] square = [(100, 100), (500, 100), (500, 300), (100, 300)];
        int Colours(string key)
        {
            var frame = Render([Sketch(key, true, square)]);
            return Enumerable.Range(150, 100).Select(x => frame[x, 200]).Distinct().Count();
        }

        Assert.Equal(1, Colours("gefahrenbereich"));
        Assert.True(Colours("kontamination") > 1);
    }

    [AvaloniaFact]
    public void A_self_crossing_area_has_no_hole()
    {
        var star = Enumerable.Range(0, 5)
            .Select(i => (300 + (Math.Sin(i * (4 * Math.PI / 5)) * 150), 200 - (Math.Cos(i * (4 * Math.PI / 5)) * 150)))
            .ToArray();

        var frame = Render([Sketch("gefahrenbereich", true, star)]);

        Assert.NotEqual(Render([])[300, 200], frame[300, 200]);
    }

    [AvaloniaFact]
    public void A_planned_line_has_gaps()
    {
        var sketch = Sketch("gibt-es-noch-nicht", false, (100, 200), (500, 200));
        var line = Color.FromUInt32(0xFF606060);
        static int Drawn(Frame frame, Color colour) => Enumerable.Range(110, 80).Count(x => frame[x, 200] == colour);

        Assert.Equal(80, Drawn(Render([sketch]), line));
        Assert.InRange(Drawn(Render([sketch.With(null, null, true, null, null)]), line), 30, 60);
    }

    [AvaloniaFact]
    public void Reversed_ticks_stand_on_the_other_side()
    {
        var sketch = Sketch("riegelstellung", false, (100, 200), (500, 200));
        var blue = Color.FromUInt32(0xFF1F55E6);
        static int Count(Frame frame, int y, Color colour) => Enumerable.Range(100, 400).Count(x => frame[x, y] == colour);

        // Drawn to the right, the left of the line is up.
        var plain = Render([sketch]);
        Assert.True(Count(plain, 194, blue) > 20);
        Assert.Equal(0, Count(plain, 206, blue));
        var reversed = Render([sketch.With(null, null, null, true, null)]);
        Assert.Equal(0, Count(reversed, 194, blue));
        Assert.True(Count(reversed, 206, blue) > 20);
    }

    [AvaloniaFact]
    public void Arrows_point_along_the_line_and_back_when_reversed()
    {
        var sketch = Sketch("rettungsweg", false, (100, 200), (500, 200));

        Assert.Empty(LayOut(sketch).Arrows);
        var along = LayOut(sketch.With(null, null, null, null, true)).Arrows;
        var back = LayOut(sketch.With(null, null, null, true, true)).Arrows;
        Assert.NotEmpty(along);
        Assert.All(along, a => Assert.True(a.Tip.X > a.Left.X && a.Tip.X > a.Right.X));
        Assert.All(back, a => Assert.True(a.Tip.X < a.Left.X && a.Tip.X < a.Right.X));
        Assert.Empty(LayOut(Sketch("riegelstellung", false, (100, 200), (500, 200)).With(null, null, null, null, true)).Arrows);
    }

    [AvaloniaFact]
    public void A_border_carries_its_text_and_name_in_a_gap_of_the_line()
    {
        var drawing = LayOut(Sketch("grenze-einsatzabschnitt", false, (100, 200), (500, 200)).With("Nord", null, null, null, null));

        var text = Assert.Single(drawing.Texts);
        Assert.Equal("EA Nord", text.Label);
        Assert.InRange(text.Bounds.Center.X, 299, 301);
        Assert.InRange(text.Bounds.Center.Y, 199, 201);
        Assert.Equal(2, drawing.Strokes.Count);
        Assert.True(drawing.Strokes[0][^1].X <= text.Bounds.Left && drawing.Strokes[1][0].X >= text.Bounds.Right);
    }

    [AvaloniaFact]
    public void Marks_are_laid_out_only_near_the_view()
    {
        // About 50 km to both sides, seen at the deepest zoom.
        const int zoom = 18;
        var sketch = MapSketch.Create(
            "riegelstellung", "Riegelstellung", false, [new GeoPoint(48.1785, 10.6), new GeoPoint(48.1785, 11.9)], DateTimeOffset.UnixEpoch, "Muster");

        foreach (var look in new[] { sketch, sketch.With("Nord", null, true, null, null) })
        {
            var drawing = SketchMarks.LayOut(SketchLayer.Shape(look), p => MapDrawing.ToScreen(Middle, zoom, Screen, p), Screen);

            Assert.InRange(drawing.Ticks.Count, 30, 60);
            Assert.InRange(drawing.Strokes.Count, 1, 60);
            Assert.All(drawing.Strokes.SelectMany(s => s), p => Assert.InRange(p.X, -60, Width + 60));
        }
    }

    [AvaloniaTheory]
    [InlineData("rettungsweg")]
    [InlineData("riegelstellung")]
    [InlineData("grenze-einsatzabschnitt")]
    public void A_line_that_crosses_the_view_again_and_again_is_drawn_without_marks(string key)
    {
        // Within every cap of a file or a sync peer, and thousands of marks if each were drawn.
        var zigzag = Enumerable.Range(0, MapSketch.MaxPoints).Select(i => (i % 2 == 0 ? 0.0 : Width, 100.0 + i)).ToArray();

        var drawing = LayOut(Sketch(key, false, zigzag).With("Nord", null, true, null, true));

        Assert.Empty(drawing.Dots);
        Assert.Empty(drawing.Ticks);
        Assert.Empty(drawing.Arrows);
        Assert.True(drawing.Texts.Count <= 1);
        Assert.Single(drawing.Strokes);
    }

    [AvaloniaFact]
    public void Marks_stay_on_their_spot_when_the_map_is_moved()
    {
        var shape = SketchLayer.Shape(Sketch("riegelstellung", false, (-900, 150), (1500, 260)));
        SketchDrawing Moved(double by) => SketchMarks.LayOut(shape, p => MapDrawing.ToScreen(Middle, Zoom, Screen, p) + new Vector(by, 0), Screen);

        var before = Moved(0).Ticks.Select(t => t.From.X).ToList();
        var after = Moved(7).Ticks.Select(t => t.From.X - 7).ToList();

        Assert.True(before.Count(b => after.Exists(a => Math.Abs(a - b) < 0.01)) >= before.Count - 1);
    }

    [AvaloniaFact]
    public void The_shortest_line_and_two_points_on_one_spot_draw_without_trouble()
    {
        foreach (var definition in SketchCatalogue.All.Where(d => !d.IsArea))
        {
            Render([Sketch(definition.Key, false, (300, 200), (300, 200)).With("Nord", null, true, null, true)]);
            Render([Sketch(definition.Key, false, (300, 200), (303, 200)).With("Nord", null, null, null, true)]);
        }

        Render([Sketch("kontamination", true, (300, 200), (300, 200), (300, 200)).With("Nord", null, true, null, null)]);
    }

    // The sheet a reviewer holds beside page 19 of the Empfehlungen.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sheet_of_all_kinds_renders(bool night)
    {
        const int row = 74;
        var sketches = new List<MapSketch>();
        foreach (var (definition, i) in SketchCatalogue.All.Select((d, i) => (d, i)))
        {
            var y = 40 + (i * row);
            foreach (var (left, planned) in new[] { (30, false), (500, true) })
            {
                (double, double)[] points = definition.IsArea
                    ? [(left, y - 20), (left + 200, y - 28), (left + 400, y - 14), (left + 360, y + 26), (left + 60, y + 24)]
                    : [(left, y + 10), (left + 120, y - 14), (left + 250, y + 12), (left + 400, y - 6)];
                sketches.Add(Sketch(definition.Key, definition.IsArea, points).With(planned ? "Nord" : null, null, planned, null, planned));
            }
        }

        var frame = Render(sketches, night, 940, (SketchCatalogue.All.Count * row) + 10, night ? "linien-flaechen-blatt-nacht.png" : "linien-flaechen-blatt.png");

        Assert.NotEqual(frame[2, 2], frame[200, 40 + (6 * row)]);
    }

    private static SketchDrawing LayOut(MapSketch sketch) =>
        SketchMarks.LayOut(SketchLayer.Shape(sketch), p => MapDrawing.ToScreen(Middle, Zoom, Screen, p), Screen);

    private static Frame Render(IReadOnlyList<MapSketch> sketches, bool night = false, int width = Width, int height = Height, string? file = null)
    {
        // The sketches are placed for the size the tests measure in; a larger sheet keeps its top left corner.
        var center = MapDrawing.ToGeo(Middle, Zoom, Screen, new Point(width / 2.0, height / 2.0));
        var map = new MapCanvasControl { Center = center, Zoom = Zoom, IsNight = night, Overlays = [.. sketches.Select(SketchLayer.Shape)] };
        var window = new Window { Content = map, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame.");
        if (file is not null)
        {
            var dir = Path.Join(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Join(dir, file));
        }

        using var buffer = frame.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);
        var result = new Frame(pixels, buffer.RowBytes, buffer.Format == Avalonia.Platform.PixelFormats.Rgba8888);
        window.Close();
        return result;
    }

    private sealed record Frame(byte[] Pixels, int RowBytes, bool IsRgba)
    {
        public Color this[int x, int y]
        {
            get
            {
                var i = (y * RowBytes) + (x * 4);
                return IsRgba ? Color.FromRgb(Pixels[i], Pixels[i + 1], Pixels[i + 2]) : Color.FromRgb(Pixels[i + 2], Pixels[i + 1], Pixels[i]);
            }
        }
    }
}
