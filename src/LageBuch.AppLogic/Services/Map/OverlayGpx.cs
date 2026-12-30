using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Xml;
using LageBuch.Domain.Files;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.AppLogic.Services.Map;

/// <summary>
/// Reads a GPX file, 1.0 or 1.1, as a Kartenebene: its tracks and routes as lines, its waypoints as
/// points. A Schlauchstrecke as FwAssist records one is recognised by what it holds, one line with a
/// Wasserentnahme and a Wasserabgabe on it, and gets its figures and its stations.
/// <para>
/// Hostile input, as <see cref="OverlayGeoJson"/>'s is, and under the same caps: read forward only,
/// without DTD or external entities, no deeper than <see cref="MaxDepth"/>, no element name longer
/// than <see cref="MaxElementNameLength"/>, every coordinate on the globe.
/// </para>
/// </summary>
public static class OverlayGpx
{
    /// <summary>The deepest nesting read. GPX needs five levels, and an extension a few more.</summary>
    public const int MaxDepth = 32;

    /// <summary>
    /// The longest element name read. The names of all open elements are joined for every element
    /// inside them, so a name megabytes long would be copied again for each.
    /// </summary>
    public const int MaxElementNameLength = 64;

    /// <summary>A station farther from the line than this, in metres, does not belong to it.</summary>
    public const double MaxStationOffset = 50;

    public const string InvalidMessage = "Die Datei ist kein gültiges GPX.";

    // How much farther than its nearest pass a station may lie from an earlier one and still belong
    // to it: where a line doubles back, both passes are a few metres of GPS error apart.
    private const double PassTolerance = 5;

    private const double EarthRadius = 6_371_000;

    private const string IntakeName = "Wasserentnahme";
    private const string OutletName = "Wasserabgabe";
    private const string PumpName = "Verstärkerpumpe";

    private static readonly OverlayStyle PlainStyle =
        new(0xFF000000 | OverlayGeoJson.DefaultRgb, 0xFF000000 | OverlayGeoJson.DefaultRgb, OverlayGeoJson.DefaultStrokeWidth);

    // The purple FwAssist draws a Schlauchstrecke in.
    private static readonly OverlayStyle HoseStyle = new(0xFF6A1B9A, 0xFF6A1B9A, 4);

    /// <summary>Reads <paramref name="bytes"/> as a Kartenebene, or says in German why it cannot be one.</summary>
    public static bool TryParse(
        byte[] bytes,
        [NotNullWhen(true)] out OverlayData? data,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        data = null;
        var content = new Content();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = IncidentFile.MaxSizeBytes,
        };
        try
        {
            using var stream = new MemoryStream(bytes);
            using var reader = XmlReader.Create(stream, settings);
            error = content.Read(reader);
        }
        catch (XmlException)
        {
            // Broken XML is the file's fault, never the Einsatz's.
            error = InvalidMessage;
        }

        if (error is not null)
        {
            return false;
        }

        data = content.Build();
        error = data is null ? OverlayGeoJson.EmptyMessage : null;
        return data is not null;
    }

    // Great-circle distance in metres.
    private static double Metres(GeoPoint a, GeoPoint b)
    {
        var (lat1, lat2) = (double.DegreesToRadians(a.Latitude), double.DegreesToRadians(b.Latitude));
        var sinLat = Math.Sin((lat2 - lat1) / 2);
        var sinLon = Math.Sin(double.DegreesToRadians(b.Longitude - a.Longitude) / 2);
        var h = (sinLat * sinLat) + (Math.Cos(lat1) * Math.Cos(lat2) * sinLon * sinLon);
        return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    // How far p lies from the piece a-b, and where along it (`start` to 1) the nearest spot is. On a
    // plane laid at p: a piece of a recorded track is metres long, so the globe's curve does not show.
    private static (double Offset, double Along) Project(GeoPoint p, GeoPoint a, GeoPoint b, double start)
    {
        var perLat = double.DegreesToRadians(1) * EarthRadius;
        var perLon = perLat * Math.Cos(double.DegreesToRadians(p.Latitude));
        var (ax, ay) = ((a.Longitude - p.Longitude) * perLon, (a.Latitude - p.Latitude) * perLat);
        var (dx, dy) = ((b.Longitude - a.Longitude) * perLon, (b.Latitude - a.Latitude) * perLat);
        var square = (dx * dx) + (dy * dy);
        var along = square > 0 ? Math.Clamp(-((ax * dx) + (ay * dy)) / square, start, 1) : start;
        var (x, y) = (ax + (along * dx), ay + (along * dy));
        return (Math.Sqrt((x * x) + (y * y)), along);
    }

    // Where along the line the station stands, no earlier than `from`: on the first pass of the line
    // that comes about as near as any later one. Null when no pass comes near enough.
    private static double? Locate(GeoPoint station, List<Fix> line, double[] distances, double from)
    {
        var passes = new List<(int Piece, double Offset, double At)>();
        for (var i = 1; i < line.Count; i++)
        {
            if (distances[i] < from)
            {
                continue;
            }

            // Of the piece that holds `from`, only the rest is still ahead.
            var length = distances[i] - distances[i - 1];
            var start = from > distances[i - 1] ? Math.Min(1, (from - distances[i - 1]) / length) : 0;
            var (offset, along) = Project(station, line[i - 1].Point, line[i].Point, start);
            if (offset <= MaxStationOffset)
            {
                passes.Add((i, offset, Math.Clamp(distances[i - 1] + (along * length), from, distances[^1])));
            }
        }

        if (passes.Count == 0)
        {
            return null;
        }

        var limit = passes.Min(p => p.Offset) + PassTolerance;
        var best = passes.FindIndex(p => p.Offset <= limit);

        // On to the nearest spot of this pass, across a spot recorded twice, but never over to another pass.
        while (best + 1 < passes.Count && passes[best + 1].Piece == passes[best].Piece + 1 && passes[best + 1].Offset <= passes[best].Offset)
        {
            best++;
        }

        return passes[best].At;
    }

    private static string? Label(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? null : trimmed[..Math.Min(trimmed.Length, HoseLine.MaxNameLength)].TrimEnd();
    }

    private static bool Is(Waypoint waypoint, string name) => string.Equals(waypoint.Name, name, StringComparison.OrdinalIgnoreCase);

    private static OverlayShape PointShape(Waypoint waypoint) =>
        new(OverlayShapeKind.Point, [[waypoint.Fix.Point]], PlainStyle, waypoint.Name, GeoBounds.Of([waypoint.Fix.Point]));

    private static OverlayShape LineShape(List<Fix> line, OverlayStyle style)
    {
        var points = line.Select(f => f.Point).ToList();
        return new OverlayShape(OverlayShapeKind.Line, [points], style, null, GeoBounds.Of(points));
    }

    // One recorded position, and its height where the file has one.
    private readonly record struct Fix(GeoPoint Point, double? Height);

    private readonly record struct Waypoint(Fix Fix, string? Name);

    private sealed class Content
    {
        private readonly List<Waypoint> _waypoints = [];
        private readonly List<List<Fix>> _lines = [];
        private string? _lineName;
        private string? _fileName;
        private int _points;

        /// <summary>Null when the whole document was read, else why it was refused.</summary>
        public string? Read(XmlReader reader)
        {
            // The open elements by depth, the root at 0. Only an element whose whole path is known
            // counts, so nothing inside an <extensions> is ever mistaken for a point.
            var path = new string[MaxDepth + 1];

            // An element's text can come in several pieces, around a comment or a CDATA section.
            var text = new StringBuilder();
            while (reader.Read())
            {
                if (reader.Depth > MaxDepth)
                {
                    return InvalidMessage;
                }

                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.LocalName.Length > MaxElementNameLength)
                    {
                        return InvalidMessage;
                    }

                    text.Clear();
                    path[reader.Depth] = reader.LocalName;
                    if (Open(reader, string.Join('/', path, 0, reader.Depth + 1)) is { } error)
                    {
                        return error;
                    }
                }
                else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                {
                    text.Append(reader.Value);
                }
                else if (reader.NodeType == XmlNodeType.EndElement)
                {
                    Text(string.Join('/', path, 0, reader.Depth + 1), text.ToString());
                    text.Clear();
                }
            }

            return null;
        }

        /// <summary>The Ebene; null when the file holds nothing to draw.</summary>
        public OverlayData? Build()
        {
            _lines.RemoveAll(l => l.Count < 2);
            var hose = TryHoseLine();
            var shapes = hose?.Shapes
                ?? [.. _lines.Select(l => LineShape(l, PlainStyle)), .. _waypoints.Select(PointShape)];
            if (shapes.Count == 0)
            {
                return null;
            }

            var bounds = shapes.Select(s => s.Bounds).Aggregate((a, b) => a.Union(b));
            return new OverlayData([new OverlayFrame(null, shapes)], bounds)
            {
                HoseLine = hose?.Line,
                Name = _lineName ?? _fileName,
            };
        }

        private string? Open(XmlReader reader, string path)
        {
            switch (path)
            {
                case "gpx/trk/trkseg" or "gpx/rte":
                    if (_lines.Count + _waypoints.Count >= OverlayGeoJson.MaxShapes)
                    {
                        return OverlayGeoJson.TooManyShapesMessage;
                    }

                    _lines.Add([]);
                    return null;
                case "gpx/wpt" or "gpx/trk/trkseg/trkpt" or "gpx/rte/rtept":
                    return OpenPoint(reader, isWaypoint: path == "gpx/wpt");
                default:
                    return reader.Depth == 0 && path != "gpx" ? InvalidMessage : null;
            }
        }

        private string? OpenPoint(XmlReader reader, bool isWaypoint)
        {
            if (GeoPoint.TryCreate(Number(reader.GetAttribute("lat")), Number(reader.GetAttribute("lon"))) is not { } point)
            {
                return InvalidMessage;
            }

            if (++_points > OverlayGeoJson.MaxPoints)
            {
                return OverlayGeoJson.TooManyPointsMessage;
            }

            if (!isWaypoint)
            {
                _lines[^1].Add(new Fix(point, null));
                return null;
            }

            if (_lines.Count + _waypoints.Count >= OverlayGeoJson.MaxShapes)
            {
                return OverlayGeoJson.TooManyShapesMessage;
            }

            _waypoints.Add(new Waypoint(new Fix(point, null), null));
            return null;
        }

        private void Text(string path, string text)
        {
            switch (path)
            {
                case "gpx/wpt/ele":
                    _waypoints[^1] = _waypoints[^1] with { Fix = _waypoints[^1].Fix with { Height = Number(text) } };
                    break;
                case "gpx/wpt/name":
                    _waypoints[^1] = _waypoints[^1] with { Name = Label(text) };
                    break;
                case "gpx/trk/trkseg/trkpt/ele" or "gpx/rte/rtept/ele":
                    _lines[^1][^1] = _lines[^1][^1] with { Height = Number(text) };
                    break;
                case "gpx/trk/name" or "gpx/rte/name":
                    _lineName ??= Label(text);
                    break;
                case "gpx/metadata/name" or "gpx/name":
                    _fileName ??= Label(text);
                    break;
                default:
                    break;
            }
        }

        private static double? Number(string? text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

        // The recording as a Schlauchstrecke, or null when it is none: then it is drawn as any GPX.
        private (HoseLine Line, List<OverlayShape> Shapes)? TryHoseLine()
        {
            var intakes = _waypoints.Where(w => Is(w, IntakeName)).ToList();
            var outlets = _waypoints.Where(w => Is(w, OutletName)).ToList();
            var pumps = _waypoints.Where(w => w.Name?.StartsWith(PumpName, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (_lines.Count != 1 || intakes.Count != 1 || outlets.Count != 1 || pumps.Count > HoseLine.MaxStations - 2)
            {
                return null;
            }

            // Driven from the Abgabe back to the Entnahme, the line is turned round: distances count
            // the way the water runs.
            var line = _lines[0].ToList();
            var intake = intakes[0];
            if (Metres(intake.Fix.Point, line[^1].Point) < Metres(intake.Fix.Point, line[0].Point))
            {
                line.Reverse();
            }

            // The pumps are listed from one end to the other, whichever way the line was driven: the
            // end that is listed first says from which.
            if (_waypoints.IndexOf(outlets[0]) < _waypoints.IndexOf(intake))
            {
                pumps.Reverse();
            }

            var distances = new double[line.Count];
            for (var i = 1; i < line.Count; i++)
            {
                distances[i] = distances[i - 1] + Metres(line[i - 1].Point, line[i].Point);
            }

            List<Waypoint> waypoints = [intake, .. pumps, outlets[0]];
            var stations = new List<HoseLineStation>();
            var shapes = new List<OverlayShape> { LineShape(line, HoseStyle) with { IsHoseLine = true } };
            var reached = 0.0;
            foreach (var waypoint in waypoints)
            {
                if (Locate(waypoint.Fix.Point, line, distances, reached) is not { } at)
                {
                    return null;
                }

                reached = at;
                var kind = stations.Count == 0 ? HoseLineStationKind.Intake
                    : stations.Count == waypoints.Count - 1 ? HoseLineStationKind.Outlet
                    : HoseLineStationKind.Pump;
                stations.Add(new HoseLineStation(kind, waypoint.Name ?? PumpName, at, waypoint.Fix.Height));
                shapes.Add(PointShape(waypoint) with { Station = new OverlayStation(kind, stations.Count, at) });
            }

            var difference = (stations[^1].HeightMetres ?? line[^1].Height) - (stations[0].HeightMetres ?? line[0].Height);
            if (HoseLine.TryCreate(distances[^1], difference, stations) is not { } hose)
            {
                return null;
            }

            // A waypoint that is no station, a hydrant noted on the way, stays a plain point.
            shapes.AddRange(_waypoints.Where(w => !waypoints.Contains(w)).Select(PointShape));
            return (hose, shapes);
        }
    }
}
