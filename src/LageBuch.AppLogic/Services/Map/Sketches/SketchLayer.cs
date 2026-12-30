using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.Services.Map.Sketches;

/// <summary>The drawn lines and areas as the map shows them, and which of them a tap is meant for.</summary>
public static class SketchLayer
{
    /// <summary>How far beside a line, in pixels, a tap still means it.</summary>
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
    /// The sketch under a tap: the nearest line within <see cref="HitRadiusPixels"/>, or else the
    /// smallest area around it, which is the one a larger area would hide.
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
                var distance = points.Zip(points.Skip(1), (a, b) => Distance(at, a, b)).Min();
                if (distance <= nearest)
                {
                    (line, nearest) = (sketch, distance);
                }
            }
            else if (Size(points) is var size && size < smallest && IsInside(points, at))
            {
                (area, smallest) = (sketch, size);
            }
        }

        return line ?? area;
    }

    private static double Size(List<(double X, double Y)> points) =>
        (points.Max(p => p.X) - points.Min(p => p.X)) * (points.Max(p => p.Y) - points.Min(p => p.Y));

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
