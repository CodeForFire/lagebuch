using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// Draws the lines and areas of the Lagekarte (#1102) after the examples of the Empfehlungen: the
/// dots of a Rettungsweg, the ticks of a Riegelstellung, the "EA" in a border. All marks keep their
/// size on the screen at every zoom, and a white rim keeps a black border readable at night.
/// </summary>
public static class SketchMarks
{
    /// <summary>How far outside the screen a line is still laid out, so that no mark is cut at its edge.</summary>
    public const double Margin = 40;

    // Beyond this much visible line, in pixels, only the line itself is drawn. No real one comes near
    // it; one made to cross the screen hundreds of times would ask for millions of marks a frame.
    private const double MaxMarkedLength = 10_000;

    private const double Rim = 2;
    private const double DotSpacing = 28;
    private const double DotRadius = 4;
    private const double TickSpacing = 16;
    private const double TickLength = 8;
    private const double ArrowSpacing = 2 * DotSpacing;
    private const double TextSpacing = 400;
    private const double TextGap = 4;
    private const double DashLength = 9;
    private const double DashSpacing = 15;
    private const double HatchSpacing = 14;
    private const double FontSize = 12;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    /// <summary>Where everything of a sketch goes on a screen of <paramref name="size"/>.</summary>
    public static SketchDrawing LayOut(OverlayShape shape, Func<Domain.ValueObjects.GeoPoint, Point> toScreen, Size size)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(toScreen);
        var look = shape.Sketch ?? throw new ArgumentException("The shape is no sketch.", nameof(shape));
        var outline = shape.Parts[0].Select(toScreen).ToList();
        var isArea = shape.Kind == OverlayShapeKind.Area;
        var path = new SketchPath(outline, isArea);
        if (path.Total <= 0)
        {
            // Every point on one spot: a dot, so that it can still be found and taken off the map.
            return new SketchDrawing(shape, outline, [], [path.Start], [], [], []);
        }

        var seen = path.Within(new Rect(size).Inflate(Margin));
        if (seen.Sum(s => s.To - s.From) > MaxMarkedLength)
        {
            return new SketchDrawing(shape, outline, [.. seen.Select(s => path.Slice(s.From, s.To))], [], [], [], []);
        }

        var (texts, gaps) = Texts(look, path, seen, isArea ? Centre(outline) : null);
        var strokes = Without(seen, gaps);
        if (look.IsPlanned)
        {
            strokes = Dashes(strokes);
        }

        var dots = look.Mark == SketchMark.Dots ? Along(seen, DotSpacing, DotSpacing / 2).Select(s => path.Place(s).At) : [];
        var ticks = look.Mark == SketchMark.Ticks ? Along(seen, TickSpacing, TickSpacing).Select(s => Tick(path.Place(s), look.IsReversed)) : [];
        var hasArrows = look is { Mark: SketchMark.Dots, HasArrows: true };
        var arrows = hasArrows ? Along(seen, ArrowSpacing, DotSpacing).Select(s => Arrow(path.Place(s), look.IsReversed)) : [];
        return new SketchDrawing(
            shape, outline, [.. strokes.Select(s => path.Slice(s.From, s.To))], [.. dots], [.. ticks], [.. arrows], texts);
    }

    /// <summary>The area and its line with every mark, for beneath the street names.</summary>
    public static void Draw(DrawingContext context, SketchDrawing drawing, Size size)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(drawing);
        var style = drawing.Shape.Style;
        var ink = new ImmutableSolidColorBrush(Color.FromUInt32(style.StrokeArgb));
        if (drawing.Shape.Kind == OverlayShapeKind.Area)
        {
            DrawArea(context, drawing, ink, size);
        }

        var line = Lines(drawing.Strokes);
        var marks = Lines([.. drawing.Ticks.Select(t => new[] { t.From, t.To }), .. drawing.Arrows.Select(a => new[] { a.Left, a.Tip, a.Right })]);
        context.DrawGeometry(null, Pen(Brushes.White, style.StrokeWidth + (2 * Rim)), line);
        context.DrawGeometry(null, Pen(Brushes.White, 2 + (2 * Rim)), marks);
        foreach (var dot in drawing.Dots)
        {
            context.DrawEllipse(Brushes.White, null, dot, DotRadius + Rim, DotRadius + Rim);
        }

        context.DrawGeometry(null, Pen(ink, style.StrokeWidth), line);
        context.DrawGeometry(null, Pen(ink, 2), marks);
        foreach (var dot in drawing.Dots)
        {
            context.DrawEllipse(ink, null, dot, DotRadius, DotRadius);
        }
    }

    /// <summary>The texts of a sketch, each on its plate, for above the street names.</summary>
    public static void DrawTexts(DrawingContext context, SketchDrawing drawing, MapStyle style)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(style);
        foreach (var text in drawing.Texts)
        {
            context.FillRectangle(style.OverlayLabelBackground, text.Bounds, 2);
            text.Text.SetForegroundBrush(style.OverlayLabelText);
            context.DrawText(text.Text, text.Bounds.TopLeft + new Vector(2, 0));
        }
    }

    private static void DrawArea(DrawingContext context, SketchDrawing drawing, ImmutableSolidColorBrush ink, Size size)
    {
        var area = new StreamGeometry();
        using (var g = area.Open())
        {
            // Filled all over, also where its outline crosses itself: a slip while tapping leaves no hole.
            g.SetFillRule(FillRule.NonZero);
            g.BeginFigure(drawing.Outline[0], isFilled: true);
            foreach (var point in drawing.Outline.Skip(1))
            {
                g.LineTo(point);
            }

            g.EndFigure(isClosed: true);
        }

        context.DrawGeometry(new ImmutableSolidColorBrush(Color.FromUInt32(drawing.Shape.Style.FillArgb)), null, area);
        if (drawing.Shape.Sketch?.Mark != SketchMark.Hatch)
        {
            return;
        }

        using (context.PushGeometryClip(area))
        {
            // Lines of one x + y each, counted from the first corner so that they move with the map.
            var pen = Pen(ink, 1.5);
            var phase = (drawing.Outline[0].X + drawing.Outline[0].Y) % HatchSpacing;
            for (var sum = phase; sum < size.Width + size.Height; sum += HatchSpacing)
            {
                context.DrawLine(pen, new Point(sum, 0), new Point(sum - size.Height, size.Height));
            }
        }
    }

    private static StreamGeometry Lines(IReadOnlyList<IReadOnlyList<Point>> lines)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        foreach (var line in lines)
        {
            g.BeginFigure(line[0], isFilled: false);
            foreach (var point in line.Skip(1))
            {
                g.LineTo(point);
            }

            g.EndFigure(isClosed: false);
        }

        return geometry;
    }

    private static ImmutablePen Pen(IImmutableBrush brush, double thickness) => new(brush, thickness, lineJoin: PenLineJoin.Round);

    // Every distance of the pattern that lies on a visible stretch.
    private static IEnumerable<double> Along(List<(double From, double To)> seen, double spacing, double first)
    {
        foreach (var (from, to) in seen)
        {
            for (var n = Math.Max(0, Math.Ceiling((from - first) / spacing)); first + (n * spacing) <= to; n++)
            {
                yield return first + (n * spacing);
            }
        }
    }

    // On a screen the left of a line running to the right is up.
    private static (Point From, Point To) Tick((Point At, Vector Direction) place, bool isReversed)
    {
        var left = new Vector(place.Direction.Y, -place.Direction.X) * (isReversed ? -TickLength : TickLength);
        return (place.At, place.At + left);
    }

    private static SketchArrow Arrow((Point At, Vector Direction) place, bool isReversed)
    {
        var along = place.Direction * (isReversed ? -1 : 1);
        var left = new Vector(along.Y, -along.X);
        return new SketchArrow(place.At + (along * 4), place.At - (along * 4) + (left * 6), place.At - (along * 4) - (left * 6));
    }

    private static List<(double From, double To)> Dashes(List<(double From, double To)> stretches)
    {
        var dashes = new List<(double From, double To)>();
        foreach (var (from, to) in stretches)
        {
            for (var start = Math.Floor(from / DashSpacing) * DashSpacing; start < to; start += DashSpacing)
            {
                var dash = (From: Math.Max(from, start), To: Math.Min(to, start + DashLength));
                if (dash.From < dash.To)
                {
                    dashes.Add(dash);
                }
            }
        }

        return dashes;
    }

    private static List<(double From, double To)> Without(List<(double From, double To)> stretches, List<(double From, double To)> gaps)
    {
        foreach (var gap in gaps)
        {
            stretches = stretches
                .SelectMany(s => new[] { (s.From, To: Math.Min(s.To, gap.From)), (From: Math.Max(s.From, gap.To), s.To) })
                .Where(s => s.From < s.To)
                .ToList();
        }

        return stretches;
    }

    // A border says what it is in a gap of its line, again and again; every other kind has only the
    // name it was given, once, above the line or in the middle of the area.
    private static (List<SketchText> Texts, List<(double From, double To)> Gaps) Texts(
        SketchLook look, SketchPath path, List<(double From, double To)> seen, Point? centre)
    {
        var label = string.Join(' ', new[] { look.LineText, look.Label }.OfType<string>());
        if (label.Length == 0)
        {
            return ([], []);
        }

        if (centre is { } middle)
        {
            return ([Text(label, middle)], []);
        }

        if (look.Mark != SketchMark.Text)
        {
            return ([Text(label, path.Place(path.Total / 2).At - new Vector(0, 18))], []);
        }

        var texts = new List<SketchText>();
        var gaps = new List<(double From, double To)>();
        foreach (var at in Along(seen, TextSpacing, (path.Total / 2) % TextSpacing))
        {
            var (spot, direction) = path.Place(at);
            var text = Text(label, spot);
            var half = TextGap + Math.Min(
                text.Bounds.Width / 2 / Math.Max(Math.Abs(direction.X), 1e-6),
                text.Bounds.Height / 2 / Math.Max(Math.Abs(direction.Y), 1e-6));
            if (at - half > TextGap && at + half < path.Total - TextGap)
            {
                texts.Add(text);
                gaps.Add((at - half, at + half));
            }
        }

        // Too short for a gap: the text stands above it.
        return texts.Count == 0 && path.Total < TextSpacing
            ? ([Text(label, path.Place(path.Total / 2).At - new Vector(0, 18))], [])
            : (texts, gaps);
    }

    private static SketchText Text(string label, Point centre)
    {
        var text = new FormattedText(label, De, FlowDirection.LeftToRight, Bold, FontSize, Brushes.Black);
        var (width, height) = (text.Width + 4, text.Height);
        return new SketchText(label, text, new Rect(centre.X - (width / 2), centre.Y - (height / 2), width, height));
    }

    // The centre of gravity, or the middle of the box where the outline encloses next to nothing.
    private static Point Centre(List<Point> outline)
    {
        // Measured from the first corner: far off the screen the products would lose their precision.
        var origin = outline[0];
        var (twice, x, y) = (0.0, 0.0, 0.0);
        for (var i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i] - origin, outline[(i + 1) % outline.Count] - origin);
            var cross = (a.X * b.Y) - (b.X * a.Y);
            twice += cross;
            x += (a.X + b.X) * cross;
            y += (a.Y + b.Y) * cross;
        }

        var box = new Rect(
            new Point(outline.Min(p => p.X), outline.Min(p => p.Y)),
            new Point(outline.Max(p => p.X), outline.Max(p => p.Y)));
        return Math.Abs(twice) > 0.2 * box.Width * box.Height && Math.Abs(twice) > 1
            ? new Point(origin.X + (x / (3 * twice)), origin.Y + (y / (3 * twice)))
            : box.Center;
    }
}

/// <summary>A sketch as laid out on the screen.</summary>
public sealed record SketchDrawing(
    OverlayShape Shape,
    IReadOnlyList<Point> Outline,
    IReadOnlyList<IReadOnlyList<Point>> Strokes,
    IReadOnlyList<Point> Dots,
    IReadOnlyList<(Point From, Point To)> Ticks,
    IReadOnlyList<SketchArrow> Arrows,
    IReadOnlyList<SketchText> Texts);

/// <summary>An arrow head on a line.</summary>
public sealed record SketchArrow(Point Tip, Point Left, Point Right);

/// <summary>A text of a sketch and the plate it stands on.</summary>
public sealed record SketchText(string Label, FormattedText Text, Rect Bounds);
