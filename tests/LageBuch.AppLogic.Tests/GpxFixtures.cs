using System.Globalization;
using System.Text;

namespace LageBuch.AppLogic.Tests;

/// <summary>GPX in the shape FwAssist writes, along the equator, where 0.001° is 111.19 m either way.</summary>
internal static class GpxFixtures
{
    /// <summary>1,000 thousandths of a degree east in ten pieces, with two pumps, one beside a piece rather than on a recorded spot.</summary>
    public static string HoseLine(string name = "Strecke Nord") => Gpx(
        Wpt(0, 0, "Wasserentnahme", 521)
        + Wpt(0.0001, 0.0035, "Verstärkerpumpe 2", 532.1)
        + Wpt(0, 0.007, "Verstärkerpumpe 3", 534.8)
        + Wpt(0, 0.01, "Wasserabgabe", 533.5)
        + Track(name, Enumerable.Range(0, 11).Select(i => (0.0, i / 1000.0))));

    public static string Gpx(string body, string version = "1.1") =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <gpx version="{version}" creator="FwAssist" xmlns="http://www.topografix.com/GPX/{version.Replace('.', '/')}">{body}</gpx>
        """;

    public static string Wpt(double lat, double lon, string name, double? height = null) =>
        $"<wpt {At(lat, lon)}>{Ele(height)}<name>{name}</name></wpt>";

    public static string Track(string name, IEnumerable<(double Lat, double Lon)> points, double? height = null) =>
        $"<trk><name>{name}</name>{Segment(points, height)}</trk>";

    public static string Segment(IEnumerable<(double Lat, double Lon)> points, double? height = null) =>
        $"<trkseg>{string.Concat(points.Select(p => $"<trkpt {At(p.Lat, p.Lon)}>{Ele(height)}</trkpt>"))}</trkseg>";

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string At(double lat, double lon) => string.Create(CultureInfo.InvariantCulture, $"lat=\"{lat:0.0000000}\" lon=\"{lon:0.0000000}\"");

    private static string Ele(double? height) => height is { } h ? string.Create(CultureInfo.InvariantCulture, $"<ele>{h}</ele>") : string.Empty;
}
