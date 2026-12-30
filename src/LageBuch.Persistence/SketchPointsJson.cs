using System.Text.Json;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Persistence;

/// <summary>
/// Reads and writes the points of a drawn line or area as the JSON stored in
/// <c>map_sketches.points</c>: <c>[[48.1781,11.2559],…]</c>, latitude first. The file may be hostile,
/// so reading never throws: a pair that is no place on the globe is left out, and a text that does
/// not read gives no points.
/// </summary>
internal static class SketchPointsJson
{
    // Two doubles of up to 24 characters each, with their brackets and commas.
    internal const int MaxLength = (MapSketch.MaxPoints * 52) + 2;

    internal static string Write(IReadOnlyList<GeoPoint> points) =>
        JsonSerializer.Serialize(points.Select(p => new[] { p.Latitude, p.Longitude }));

    internal static IReadOnlyList<GeoPoint> Read(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxLength)
        {
            return [];
        }

        try
        {
            return (JsonSerializer.Deserialize<double[]?[]>(json) ?? [])
                .Select(p => p is [var latitude, var longitude] ? GeoPoint.TryCreate(latitude, longitude) : null)
                .OfType<GeoPoint>()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
