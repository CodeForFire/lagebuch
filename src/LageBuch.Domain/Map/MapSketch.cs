using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain.Map;

/// <summary>
/// A line or an area drawn on the Lagekarte (#1102), such as a Riegelstellung or an überschwemmtes
/// Gebiet. Like a <see cref="MapSign"/> it stores its name beside the key it is drawn by, and
/// whether it is an area: a build that does not know the key still draws the right shape and says
/// what was meant.
/// </summary>
public sealed record MapSketch
{
    public const int MaxKeyLength = 64;

    public const int MaxNameLength = 120;

    public const int MaxLabelLength = 40;

    /// <summary>The most points of one line or area: plenty for tapping by hand, and small enough
    /// for the snapshot every sync pushes.</summary>
    public const int MaxPoints = 200;

    private const string UnknownKey = "unbekannt";
    private const string UnknownName = "Zeichnung";

    private MapSketch(Guid id, string key, string name, bool isArea, IReadOnlyList<GeoPoint> points, DateTimeOffset drawnAt, string drawnBy)
    {
        Id = id;
        Key = key;
        Name = name;
        IsArea = isArea;
        Points = points;
        DrawnAt = drawnAt;
        DrawnBy = drawnBy;
    }

    public Guid Id { get; }

    /// <summary>What the sketch is drawn by in the app's own set.</summary>
    public string Key { get; }

    /// <summary>What this kind of line or area was called when it was drawn.</summary>
    public string Name { get; }

    /// <summary>The Lagebuchführer's own name for this one, such as "Nord"; null without one.</summary>
    public string? Label { get; private init; }

    /// <summary>An area, closed from its last point to its first; otherwise a line.</summary>
    public bool IsArea { get; }

    public IReadOnlyList<GeoPoint> Points { get; private init; }

    /// <summary>When the sketch was put on the map. Changing it keeps this time.</summary>
    public DateTimeOffset DrawnAt { get; }

    public string DrawnBy { get; }

    /// <summary>Planned or expected, not there yet: drawn dashed.</summary>
    public bool IsPlanned { get; private init; }

    /// <summary>Its ticks stand on the other side of the line, and its arrows point the other way.</summary>
    public bool IsReversed { get; private init; }

    public bool HasArrows { get; private init; }

    /// <summary>The kind, and the Lagebuchführer's own name where there is one: "Grenze eines Einsatzabschnittes (Nord)".</summary>
    public string Title => Label is null ? Name : $"{Name} ({Label})";

    /// <summary>The fewest points that make a line, or an area.</summary>
    public static int MinPoints(bool isArea) => isArea ? 3 : 2;

    public static MapSketch Create(string key, string name, bool isArea, IReadOnlyList<GeoPoint> points, DateTimeOffset drawnAt, string drawnBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(drawnBy);
        if (key.Trim().Length > MaxKeyLength || name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException("Bezeichnung der Linie oder Fläche ist zu lang.", nameof(name));
        }

        return new MapSketch(Guid.NewGuid(), key.Trim(), name.Trim(), isArea, Checked(points, isArea), drawnAt, drawnBy);
    }

    /// <summary>
    /// The load path (SQLite and a host's snapshot). Never throws on a value: a damaged row reads
    /// back as the nearest valid sketch, or as null when too few points are left to draw one.
    /// </summary>
    public static MapSketch? Rehydrate(
        Guid id,
        string? key,
        string? name,
        string? label,
        bool isArea,
        IReadOnlyList<GeoPoint> points,
        DateTimeOffset drawnAt,
        string? drawnBy,
        bool isPlanned,
        bool isReversed,
        bool hasArrows)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < MinPoints(isArea))
        {
            return null;
        }

        return new MapSketch(
            id,
            Capped(key, MaxKeyLength) ?? UnknownKey,
            Capped(name, MaxNameLength) ?? UnknownName,
            isArea,
            [.. points.Take(MaxPoints)],
            drawnAt,
            drawnBy ?? string.Empty)
        {
            Label = Capped(label, MaxLabelLength),
            IsPlanned = isPlanned,
            IsReversed = isReversed,
            HasArrows = hasArrows,
        };
    }

    /// <summary>The sketch with the given changes; null leaves a value as it is, and an empty label clears it.</summary>
    public MapSketch With(string? label, IReadOnlyList<GeoPoint>? points, bool? isPlanned, bool? isReversed, bool? hasArrows)
    {
        if (label?.Trim().Length > MaxLabelLength)
        {
            throw new ArgumentException($"Die Bezeichnung hat höchstens {MaxLabelLength} Zeichen.", nameof(label));
        }

        return this with
        {
            Label = label is null ? Label : Capped(label, MaxLabelLength),
            Points = points is null ? Points : Checked(points, IsArea),
            IsPlanned = isPlanned ?? IsPlanned,
            IsReversed = isReversed ?? IsReversed,
            HasArrows = hasArrows ?? HasArrows,
        };
    }

    // A copy, so whoever drew it cannot change it afterwards.
    private static IReadOnlyList<GeoPoint> Checked(IReadOnlyList<GeoPoint> points, bool isArea)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < MinPoints(isArea))
        {
            throw new ArgumentException(isArea ? "Eine Fläche braucht mindestens 3 Punkte." : "Eine Linie braucht mindestens 2 Punkte.", nameof(points));
        }

        if (points.Count > MaxPoints)
        {
            throw new ArgumentException($"Eine Linie oder Fläche hat höchstens {MaxPoints} Punkte.", nameof(points));
        }

        return [.. points];
    }

    private static string? Capped(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed[..Math.Min(trimmed.Length, maxLength)].TrimEnd();
    }
}
