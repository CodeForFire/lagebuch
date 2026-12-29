using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LageBuch.AppLogic.Services.Map;
using LageBuch.Domain;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.App.Shared.Controls;

/// <summary>
/// A Schlauchstrecke on the map, drawn the way FwAssist draws it, so a crew that recorded it there
/// knows it at once: a dashed purple line on white, a blue drop at the Entnahme, a numbered orange
/// disc for each Verstärkerpumpe, a red square at the Abgabe. Every symbol stands centred on its
/// spot, with a flag beside it: how far along a pump stands, and what the two ends are. The colours
/// are the symbols' own, by day and by night, each on a contour that sets it off from either map.
/// </summary>
public static class HoseLineMarkers
{
    // How far a symbol reaches from its spot, its contour included: the tip of the drop stands higher.
    private const double Reach = 12;
    private const double DropReach = 18;

    private const double Radius = 10;
    private const double FlagGap = 3;
    private const double FlagPadding = 5;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly IImmutableBrush Ink = Solid(0x21, 0x15, 0x05);
    private static readonly IPen SymbolContour = new ImmutablePen(Brushes.White, 2, lineJoin: PenLineJoin.Round);
    private static readonly IPen PumpContour = new ImmutablePen(Ink, 2);
    private static readonly IPen GlyphPen = new ImmutablePen(Brushes.White, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    // The drop: round about the spot, its tip above. The pennant marks where the line ends.
    private static readonly Geometry Drop = Geometry.Parse("M0,-17 C3,-11 10,-6 10,0 A10,10 0 1 1 -10,0 C-10,-6 -3,-11 0,-17 Z");
    private static readonly Geometry Pennant = Geometry.Parse("M-4,6 V-6 H5 L2.5,-3 L5,0 H-4");

    /// <summary>Under the dashes, so the line reads on forest, water and the night map alike.</summary>
    public static IPen Casing { get; } = new ImmutablePen(Brushes.White, 8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    public static IImmutableBrush IntakeBrush { get; } = Solid(0x0B, 0x57, 0xA4);

    public static IImmutableBrush PumpBrush { get; } = Solid(0xFF, 0xB2, 0x3E);

    public static IImmutableBrush OutletBrush { get; } = Solid(0xC6, 0x1C, 0x10);

    /// <summary>The dashes, in the shape's own colour and width.</summary>
    public static IPen Dashes(OverlayStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return new ImmutablePen(
            new ImmutableSolidColorBrush(Color.FromUInt32(style.StrokeArgb)),
            style.StrokeWidth,
            new ImmutableDashStyle([3, 1.5], 0),
            lineJoin: PenLineJoin.Round);
    }

    /// <summary>
    /// The stations among the <paramref name="shapes"/> that lie on the screen. A flag goes to the
    /// right of its symbol, else to the left, above or below, wherever it is whole on the screen and
    /// covers no symbol and no other flag; where none of the four is free, the symbol stands alone. A side
    /// that covers none of <paramref name="hydrants"/>, the water points' signs, is taken first.
    /// </summary>
    public static IReadOnlyList<HoseLineMarker> LayOut(IReadOnlyList<OverlayShape> shapes, GeoPoint center, int zoom, Size size, double rotation, IReadOnlyList<Rect>? hydrants = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        var screen = new Rect(size);
        var stations = new List<(OverlayStation Station, Point At)>();
        foreach (var shape in shapes)
        {
            if (shape.Station is not { } station)
            {
                continue;
            }

            var at = MapDrawing.ToScreen(center, zoom, size, shape.Parts[0][0], rotation);
            if (screen.Intersects(Around(station.Kind, at)))
            {
                stations.Add((station, at));
            }
        }

        var taken = stations.Select(s => Around(s.Station.Kind, s.At)).ToList();
        var markers = new List<HoseLineMarker>();
        foreach (var (station, at) in stations)
        {
            var text = Text(FlagText(station), 12);
            var flag = FlagPlaces(at, new Size(text.Width + (2 * FlagPadding), text.Height + 4))
                .Where(place => screen.Contains(place) && !taken.Any(t => t.Intersects(place)))
                .OrderBy(place => hydrants?.Any(h => h.Intersects(place)) == true)
                .Select(place => (Rect?)place)
                .FirstOrDefault();
            if (flag is { } placed)
            {
                taken.Add(placed);
            }

            markers.Add(new HoseLineMarker(station, at, flag, text));
        }

        return markers;
    }

    public static void Draw(DrawingContext context, HoseLineMarker marker)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(marker);
        var colour = marker.Station.Kind switch
        {
            HoseLineStationKind.Intake => IntakeBrush,
            HoseLineStationKind.Outlet => OutletBrush,
            _ => PumpBrush,
        };
        if (marker.Flag is { } flag)
        {
            var edge = marker.Station.Kind == HoseLineStationKind.Pump ? Ink : colour;
            context.DrawRectangle(Brushes.White, new ImmutablePen(edge, 1.5), flag, 3, 3);
            context.DrawText(marker.Text, new Point(flag.X + FlagPadding, flag.Y + 2));
        }

        var at = marker.At;
        switch (marker.Station.Kind)
        {
            case HoseLineStationKind.Intake:
                DrawAt(context, at, colour, SymbolContour, Drop);
                DrawNumber(context, marker, Brushes.White);
                break;
            case HoseLineStationKind.Outlet:
                context.DrawRectangle(colour, SymbolContour, new Rect(at.X - Radius, at.Y - Radius, 2 * Radius, 2 * Radius));
                DrawAt(context, at, null, GlyphPen, Pennant);
                break;
            default:
                context.DrawEllipse(colour, PumpContour, at, Radius, Radius);
                DrawNumber(context, marker, Ink);
                break;
        }
    }

    private static void DrawAt(DrawingContext context, Point at, IBrush? fill, IPen pen, Geometry geometry)
    {
        using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y)))
        {
            context.DrawGeometry(fill, pen, geometry);
        }
    }

    private static void DrawNumber(DrawingContext context, HoseLineMarker marker, IBrush ink)
    {
        var number = Text(Formatting.UngroupedNumber(marker.Station.Number), 13, ink);
        context.DrawText(number, new Point(marker.At.X - (number.Width / 2), marker.At.Y - (number.Height / 2)));
    }

    private static string FlagText(OverlayStation station) => station.Kind switch
    {
        HoseLineStationKind.Intake => "Entnahme",
        HoseLineStationKind.Outlet => "Abgabe",
        _ => Formatting.GroupedMetres(station.DistanceMetres),
    };

    internal static Rect Around(HoseLineStationKind kind, Point at)
    {
        var above = kind == HoseLineStationKind.Intake ? DropReach : Reach;
        return new Rect(at.X - Reach, at.Y - above, 2 * Reach, above + Reach);
    }

    private static Rect[] FlagPlaces(Point at, Size flag)
    {
        const double away = Reach + FlagGap;

        // Above clears the tip of the drop, which stands higher than the other symbols reach.
        const double above = DropReach + FlagGap;
        return
        [
            new Rect(new Point(at.X + away, at.Y - (flag.Height / 2)), flag),
            new Rect(new Point(at.X - away - flag.Width, at.Y - (flag.Height / 2)), flag),
            new Rect(new Point(at.X - (flag.Width / 2), at.Y - above - flag.Height), flag),
            new Rect(new Point(at.X - (flag.Width / 2), at.Y + away), flag),
        ];
    }

    private static FormattedText Text(string text, double size, IBrush? ink = null) =>
        new(text, De, FlowDirection.LeftToRight, Bold, size, ink ?? Ink);

    private static ImmutableSolidColorBrush Solid(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));
}

/// <summary>A station as laid out on the screen: its symbol's spot, and its flag where there is room for one.</summary>
public sealed record HoseLineMarker(OverlayStation Station, Point At, Rect? Flag, FormattedText Text)
{
    /// <summary>What a street's name keeps clear of.</summary>
    public Rect Bounds => Flag is { } flag ? HoseLineMarkers.Around(Station.Kind, At).Union(flag) : HoseLineMarkers.Around(Station.Kind, At);
}
