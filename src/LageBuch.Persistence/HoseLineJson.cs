using System.Text.Json;
using LageBuch.Domain.Map;

namespace LageBuch.Persistence;

/// <summary>
/// Reads and writes a Schlauchstrecke's figures as the JSON object stored in
/// <c>map_overlays.hose_line</c>. The file may be hostile, so reading never throws: figures that do
/// not read cost the figures, not the Ebene.
/// </summary>
internal static class HoseLineJson
{
    // Covers the largest object the writer can produce: every station's name may escape to six
    // chars per char, beside its three numbers and the property names.
    internal const int MaxLength = (HoseLine.MaxStations * ((HoseLine.MaxNameLength * 6) + 200)) + 200;

    internal static string? Write(HoseLine? line) =>
        line is null ? null : JsonSerializer.Serialize(new Row(line.LengthMetres, line.HeightDifferenceMetres, line.Stations));

    internal static HoseLine? Read(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxLength)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Row>(json) is { } row
                ? HoseLine.TryCreate(row.LengthMetres, row.HeightDifferenceMetres, row.Stations)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Row(double LengthMetres, double? HeightDifferenceMetres, IReadOnlyList<HoseLineStation?>? Stations);
}
