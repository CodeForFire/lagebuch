namespace LageBuch.Domain.Map;

/// <summary>
/// The figures of a recorded Schlauchstrecke, copied from its GPX file when it is imported: its
/// length, how much higher the Wasserabgabe lies than the Wasserentnahme, and its stations in the
/// order the water passes them. The Bericht prints these; the map draws from the file itself.
/// </summary>
/// <remarks>
/// The figures may come from a sync peer or a file someone handed over, so nothing that is not a
/// plausible line gets in: see <see cref="TryCreate"/>.
/// </remarks>
public sealed record HoseLine
{
    /// <summary>The most stations one line carries, the Entnahme and the Abgabe included.</summary>
    public const int MaxStations = 50;

    public const int MaxNameLength = 120;

    /// <summary>1,000 km: far past any hose, and small enough to print.</summary>
    public const double MaxLengthMetres = 1_000_000;

    /// <summary>Every height on land lies within this many metres of NHN.</summary>
    public const double MaxHeightMetres = 10_000;

    private HoseLine(double lengthMetres, double? heightDifferenceMetres, IReadOnlyList<HoseLineStation> stations)
    {
        LengthMetres = lengthMetres;
        HeightDifferenceMetres = heightDifferenceMetres;
        Stations = stations;
    }

    public double LengthMetres { get; }

    /// <summary>The Abgabe's height less the Entnahme's; null when the recording lacks either.</summary>
    public double? HeightDifferenceMetres { get; }

    /// <summary>The Entnahme first, the Abgabe last, the Verstärkerpumpen between them.</summary>
    public IReadOnlyList<HoseLineStation> Stations { get; }

    public int PumpCount => Stations.Count(s => s.Kind == HoseLineStationKind.Pump);

    /// <summary>The line, or an <see cref="ArgumentException"/> when the figures are none.</summary>
    public static HoseLine Create(double lengthMetres, double? heightDifferenceMetres, IReadOnlyList<HoseLineStation?>? stations) =>
        TryCreate(lengthMetres, heightDifferenceMetres, stations)
        ?? throw new ArgumentException("Die Angaben zur Schlauchstrecke sind ungültig.", nameof(stations));

    /// <summary>
    /// The line, or null when a figure is not finite or out of range, a name is missing or too long,
    /// or the stations do not run from one Entnahme over the pumps to one Abgabe.
    /// </summary>
    public static HoseLine? TryCreate(double lengthMetres, double? heightDifferenceMetres, IReadOnlyList<HoseLineStation?>? stations)
    {
        if (!double.IsFinite(lengthMetres) || lengthMetres is <= 0 or > MaxLengthMetres
            || !IsHeight(heightDifferenceMetres, 2 * MaxHeightMetres)
            || stations is null
            || stations.Count is < 2 or > MaxStations)
        {
            return null;
        }

        var kept = new List<HoseLineStation>(stations.Count);
        double reached = 0;
        for (var i = 0; i < stations.Count; i++)
        {
            var expected = i == 0 ? HoseLineStationKind.Intake
                : i == stations.Count - 1 ? HoseLineStationKind.Outlet
                : HoseLineStationKind.Pump;
            if (stations[i] is not { } station
                || station.Kind != expected
                || string.IsNullOrWhiteSpace(station.Name)
                || station.Name.Length > MaxNameLength
                || !double.IsFinite(station.DistanceMetres)
                || station.DistanceMetres < reached
                || station.DistanceMetres > lengthMetres
                || !IsHeight(station.HeightMetres, MaxHeightMetres))
            {
                return null;
            }

            reached = station.DistanceMetres;
            kept.Add(station);
        }

        return new HoseLine(lengthMetres, heightDifferenceMetres, kept);
    }

    /// <summary>By value, the stations included: a list compares by reference otherwise.</summary>
    public bool Equals(HoseLine? other) =>
        other is not null
        && LengthMetres.Equals(other.LengthMetres)
        && Nullable.Equals(HeightDifferenceMetres, other.HeightDifferenceMetres)
        && Stations.SequenceEqual(other.Stations);

    public override int GetHashCode() => HashCode.Combine(LengthMetres, HeightDifferenceMetres, Stations.Count);

    private static bool IsHeight(double? value, double limit) =>
        value is not { } height || (double.IsFinite(height) && Math.Abs(height) <= limit);
}
