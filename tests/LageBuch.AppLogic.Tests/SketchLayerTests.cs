using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.Tests;

public class SketchLayerTests
{
    private const int Zoom = 17;
    private static readonly (double X, double Y) Origin = WebMercator.ToWorldPixel(new GeoPoint(48.1785, 11.2555), Zoom);

    // A place so many pixels right of and below the origin on the screen.
    private static GeoPoint At(double x, double y) => WebMercator.ToGeo(Origin.X + x, Origin.Y + y, Zoom);

    private static MapSketch Sketch(string key, bool isArea, params (double X, double Y)[] points) =>
        MapSketch.Create(key, $"Name {key}", isArea, [.. points.Select(p => At(p.X, p.Y))], DateTimeOffset.UnixEpoch, "Muster");

    private static MapSketch Square(string key, double from, double to) =>
        Sketch(key, true, (from, from), (to, from), (to, to), (from, to));

    [Fact]
    public void A_tap_12_pixels_beside_a_line_finds_it_and_13_does_not()
    {
        var line = Sketch("riegelstellung", false, (0, 0), (100, 0), (100, 100));

        Assert.Same(line, SketchLayer.At([line], At(50, 11.9), Zoom));
        Assert.Same(line, SketchLayer.At([line], At(88.1, 60), Zoom));
        Assert.Null(SketchLayer.At([line], At(50, -12.5), Zoom));
        Assert.Same(line, SketchLayer.At([line], At(-11.9, 0), Zoom));
        Assert.Null(SketchLayer.At([line], At(-12.5, 0), Zoom));
    }

    [Fact]
    public void A_line_is_not_closed_from_its_end_to_its_start()
    {
        var line = Sketch("riegelstellung", false, (0, 0), (100, 0), (100, 100));

        Assert.Null(SketchLayer.At([line], At(50, 50), Zoom));
    }

    [Fact]
    public void The_nearest_of_two_lines_is_found()
    {
        var near = Sketch("a", false, (0, 0), (100, 0));
        var far = Sketch("b", false, (0, 14), (100, 14));

        Assert.Same(near, SketchLayer.At([near, far], At(50, 6), Zoom));
        Assert.Same(near, SketchLayer.At([far, near], At(50, 6), Zoom));
    }

    [Fact]
    public void A_line_wins_over_the_area_it_crosses()
    {
        var area = Square("gefahrenbereich", 0, 100);
        var line = Sketch("riegelstellung", false, (-50, 50), (150, 50));

        Assert.Same(line, SketchLayer.At([line, area], At(50, 55), Zoom));
        Assert.Same(area, SketchLayer.At([line, area], At(50, 80), Zoom));
    }

    [Fact]
    public void The_smaller_of_two_nested_areas_is_found()
    {
        var large = Square("a", 0, 200);
        var small = Square("b", 50, 100);

        Assert.Same(small, SketchLayer.At([large, small], At(75, 75), Zoom));
        Assert.Same(small, SketchLayer.At([small, large], At(75, 75), Zoom));
        Assert.Same(large, SketchLayer.At([large, small], At(150, 150), Zoom));
    }

    [Fact]
    public void A_tap_on_the_outline_of_an_area_finds_it_from_outside_too()
    {
        var area = Square("a", 0, 100);

        foreach (var (x, y) in new (double, double)[] { (0, 0), (100, 100), (111.9, 50), (50, -11.9), (-11.9, 50) })
        {
            Assert.Same(area, SketchLayer.At([area], At(x, y), Zoom));
        }
    }

    [Fact]
    public void A_tap_beside_everything_finds_nothing()
    {
        var area = Square("a", 0, 100);

        Assert.Null(SketchLayer.At([area], At(112.5, 50), Zoom));
        Assert.Null(SketchLayer.At([area], At(50, -12.5), Zoom));
        Assert.Null(SketchLayer.At([area], At(-12.5, 50), Zoom));
        Assert.Null(SketchLayer.At([], At(0, 0), Zoom));
    }

    [Fact]
    public void The_middle_of_a_self_crossing_area_belongs_to_it()
    {
        // A pentagram: drawn through once, its middle is wound around twice.
        var star = Sketch("a", true, [.. Enumerable.Range(0, 5).Select(i => (Math.Sin(i * (4 * Math.PI / 5)) * 100, -Math.Cos(i * (4 * Math.PI / 5)) * 100))]);

        Assert.Same(star, SketchLayer.At([star], At(0, 0), Zoom));
    }

    [Fact]
    public void A_sketch_is_drawn_as_its_kind_with_its_marks()
    {
        var sketch = Sketch("grenze-einsatzabschnitt", false, (0, 0), (100, 0)).With("Nord", null, true, true, true);

        var shape = SketchLayer.Shape(sketch);

        Assert.Equal((OverlayShapeKind.Line, 0xFF000000u, 0u), (shape.Kind, shape.Style.StrokeArgb, shape.Style.FillArgb));
        Assert.Equal(new SketchLook(SketchMark.Text, "EA", "Nord", IsPlanned: true, IsReversed: true, HasArrows: true), shape.Sketch);
        Assert.Same(sketch.Points, Assert.Single(shape.Parts));
        Assert.Equal(GeoBounds.Of(sketch.Points), shape.Bounds);
        Assert.Equal(OverlayShapeKind.Area, SketchLayer.Shape(Square("kontamination", 0, 9)).Kind);
    }

    [Fact]
    public void An_unknown_key_is_drawn_plain_with_its_own_name()
    {
        var area = SketchLayer.Shape(Square("gibt-es-noch-nicht", 0, 100));
        var line = SketchLayer.Shape(Sketch("gibt-es-noch-nicht", false, (0, 0), (9, 9)).With("Nord", null, null, null, null));

        Assert.Equal((0xFF606060u, 0x40606060u), (area.Style.StrokeArgb, area.Style.FillArgb));
        Assert.Equal(new SketchLook(SketchMark.None, null, "Name gibt-es-noch-nicht", false, false, false), area.Sketch);
        Assert.Equal(0u, line.Style.FillArgb);
        Assert.Equal("Name gibt-es-noch-nicht (Nord)", line.Sketch?.Label);
    }
}
