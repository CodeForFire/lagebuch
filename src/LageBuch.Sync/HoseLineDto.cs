using LageBuch.Domain.Map;

namespace LageBuch.Sync;

/// <summary>A Schlauchstrecke's figures on the wire (protocol 51), in the command that imports it and in the snapshot.</summary>
public sealed record HoseLineDto(double LengthMetres, double? HeightDifferenceMetres, IReadOnlyList<HoseLineStationDto?>? Stations)
{
    public static HoseLineDto? From(HoseLine? line) =>
        line is null
            ? null
            : new HoseLineDto(
                line.LengthMetres,
                line.HeightDifferenceMetres,
                line.Stations.Select(s => new HoseLineStationDto(s.Kind, s.Name, s.DistanceMetres, s.HeightMetres)).ToList());

    /// <summary>For a peer's command: figures that are none refuse the import.</summary>
    public HoseLine ToDomain() => HoseLine.Create(LengthMetres, HeightDifferenceMetres, DomainStations());

    /// <summary>For a host's snapshot: figures that are none are left out.</summary>
    public HoseLine? TryToDomain() => HoseLine.TryCreate(LengthMetres, HeightDifferenceMetres, DomainStations());

    private List<HoseLineStation?>? DomainStations() =>
        Stations?.Select(s => s is null ? null : new HoseLineStation(s.Kind, s.Name ?? string.Empty, s.DistanceMetres, s.HeightMetres)).ToList();
}

public sealed record HoseLineStationDto(HoseLineStationKind Kind, string? Name, double DistanceMetres, double? HeightMetres);
