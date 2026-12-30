using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>The drawn lines and areas as the map shows them, and which of them a tap is meant for.</summary>
public static class SketchLayer
{
    /// <summary>How far beside a line or an outline, in pixels, a tap still means it.</summary>
    public const double HitRadiusPixels = 12;

    private const double StrokeWidth = 3;
    private const uint UnknownArgb = 0xFF606060;

    /// <summary>The sketch as the map draws it. A key this build does not know is drawn plainly and says its name.</summary>
    public static OverlayShape Shape(MapSketch sketch)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        var definition = SketchCatalogue.Find(sketch.Key);
        var colour = definition?.StrokeArgb ?? UnknownArgb;
        return new OverlayShape(
            sketch.IsArea ? OverlayShapeKind.Area : OverlayShapeKind.Line,
            [sketch.Points],
            new OverlayStyle(sketch.IsArea ? SketchCatalogue.Tint(colour) : 0, colour, StrokeWidth),
            null,
            GeoBounds.Of(sketch.Points))
        {
            Sketch = new SketchLook(
                definition?.Mark ?? SketchMark.None,
                definition?.LineText,
                definition is null ? sketch.Title : sketch.Label,
                sketch.IsPlanned,
                sketch.IsReversed,
                sketch.HasArrows),
        };
    }

    /// <summary>
    /// A line or area while it is drawn: what its points make so far, and every point as a dot, so
    /// that the first tap shows already.
    /// </summary>
    public static IReadOnlyList<OverlayShape> Shapes(SketchDefinition kind, IReadOnlyList<GeoPoint> points)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            return [];
        }

        var isArea = kind.IsArea && points.Count >= MapSketch.MinPoints(isArea: true);
        var style = new OverlayStyle(isArea ? kind.FillArgb : 0, kind.StrokeArgb, StrokeWidth);
        var bounds = GeoBounds.Of(points);
        var dots = new OverlayShape(OverlayShapeKind.Point, [.. points.Select(p => new[] { p })], style, null, bounds);
        if (points.Count < MapSketch.MinPoints(isArea: false))
        {
            return [dots];
        }

        var look = new SketchLook(kind.Mark, kind.LineText, null, IsPlanned: false, IsReversed: false, HasArrows: false);
        return [new OverlayShape(isArea ? OverlayShapeKind.Area : OverlayShapeKind.Line, [points], style, null, bounds) { Sketch = look }, dots];
    }

    /// <summary>
    /// Whether two sketches are drawn alike. A joined device reads every sketch anew with each change
    /// of the Einsatz, so the same one comes as another instance.
    /// </summary>
    public static IEqualityComparer<OverlayShape> SameLook { get; } = EqualityComparer<OverlayShape>.Create(
        (a, b) => a is not null && b is not null
            && a.Kind == b.Kind && a.Style == b.Style && a.Sketch == b.Sketch
            && a.Parts[0].SequenceEqual(b.Parts[0]),
        s => s.Bounds.GetHashCode());

    /// <summary>
    /// The sketch under a tap: the nearest line within <see cref="HitRadiusPixels"/>, or else the
    /// smallest area around it, which is the one a larger area would hide. An area's outline is as
    /// wide to the finger as a line.
    /// </summary>
    public static MapSketch? At(IReadOnlyList<MapSketch> sketches, GeoPoint tap, int zoom)
    {
        ArgumentNullException.ThrowIfNull(sketches);
        ArgumentNullException.ThrowIfNull(tap);
        var at = WebMercator.ToWorldPixel(tap, zoom);
        MapSketch? line = null;
        MapSketch? area = null;
        var nearest = HitRadiusPixels;
        var smallest = double.MaxValue;
        foreach (var sketch in sketches)
        {
            var points = sketch.Points.Select(p => WebMercator.ToWorldPixel(p, zoom)).ToList();
            if (!sketch.IsArea)
            {
                var distance = Distance(at, points);
                if (distance <= nearest)
                {
                    (line, nearest) = (sketch, distance);
                }
            }
            else if (Size(points) is var size && size < smallest
                && (IsInside(points, at) || Distance(at, [.. points, points[0]]) <= HitRadiusPixels))
            {
                (area, smallest) = (sketch, size);
            }
        }

        return line ?? area;
    }

    private static double Size(List<(double X, double Y)> points) =>
        (points.Max(p => p.X) - points.Min(p => p.X)) * (points.Max(p => p.Y) - points.Min(p => p.Y));

    private static double Distance((double X, double Y) at, List<(double X, double Y)> line) =>
        line.Zip(line.Skip(1), (a, b) => Distance(at, a, b)).Min();

    private static double Distance((double X, double Y) at, (double X, double Y) a, (double X, double Y) b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var squared = (dx * dx) + (dy * dy);
        var t = squared > 0 ? Math.Clamp((((at.X - a.X) * dx) + ((at.Y - a.Y) * dy)) / squared, 0, 1) : 0;
        return double.Hypot(at.X - a.X - (t * dx), at.Y - a.Y - (t * dy));
    }

    // Whether the outline winds around the spot, the same rule the area is filled by: where it
    // crosses itself, the middle belongs to it.
    private static bool IsInside(List<(double X, double Y)> points, (double X, double Y) at)
    {
        var winding = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            var side = ((b.X - a.X) * (at.Y - a.Y)) - ((at.X - a.X) * (b.Y - a.Y));
            if (a.Y <= at.Y && b.Y > at.Y && side > 0)
            {
                winding++;
            }
            else if (a.Y > at.Y && b.Y <= at.Y && side < 0)
            {
                winding--;
            }
        }

        return winding != 0;
    }
}
