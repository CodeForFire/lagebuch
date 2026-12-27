using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain.Map;

/// <summary>
/// A taktisches Zeichen placed on the Lagekarte (#1079), such as Gesperrt or Vollbrand. The name is
/// stored beside the key it is drawn by: the set of signs may change between releases and between
/// two devices, and an old Einsatz still has to say what was marked (see AGENTS.md, Stammdaten in
/// an incident). A key this build cannot draw is therefore shown with its name, never refused.
/// </summary>
public sealed record MapSign
{
    public const int MaxKeyLength = 64;

    public const int MaxNameLength = 120;

    /// <summary>
    /// The one sign that is never placed as a sign: a Bereitstellungsraum on the map is always one of
    /// the Organisation's (#966), so nobody sees a second one there that the Organisation lacks.
    /// </summary>
    public const string BereitstellungsraumKey = "bereitstellungsraum";

    private const string UnknownKey = "unbekannt";
    private const string UnknownName = "Taktisches Zeichen";

    private MapSign(Guid id, string key, string name, GeoPoint position, DateTimeOffset placedAt, string placedBy)
    {
        Id = id;
        Key = key;
        Name = name;
        Position = position;
        PlacedAt = placedAt;
        PlacedBy = placedBy;
    }

    public Guid Id { get; }

    /// <summary>What the sign is drawn by in the app's own set.</summary>
    public string Key { get; }

    /// <summary>What the sign was called when it was placed.</summary>
    public string Name { get; }

    public GeoPoint Position { get; private init; }

    /// <summary>When the sign was put on the map. Moving it keeps this time.</summary>
    public DateTimeOffset PlacedAt { get; }

    public string PlacedBy { get; }

    /// <summary>Hinweis auf Vermutung: a "?" in front of the sign.</summary>
    public bool IsSuspected { get; private init; }

    /// <summary>Hinweis auf akute Situation: a "!" in front of the sign.</summary>
    public bool IsAcute { get; private init; }

    /// <summary>The sign's turn in degrees clockwise, 0 to 359, measured from the map's north.</summary>
    public int Rotation { get; private init; }

    public static MapSign Create(string key, string name, GeoPoint position, DateTimeOffset placedAt, string placedBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentException.ThrowIfNullOrWhiteSpace(placedBy);
        if (key.Trim().Length > MaxKeyLength || name.Trim().Length > MaxNameLength)
        {
            throw new ArgumentException("Bezeichnung des taktischen Zeichens ist zu lang.", nameof(name));
        }

        if (string.Equals(key.Trim(), BereitstellungsraumKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Ein Bereitstellungsraum wird in der Organisation eingerichtet und von dort platziert.", nameof(key));
        }

        return new MapSign(Guid.NewGuid(), key.Trim(), name.Trim(), position, placedAt, placedBy);
    }

    /// <summary>
    /// The load path (SQLite and a host's snapshot). Never throws on a value: a damaged row reads
    /// back as the nearest valid sign, because its place on the map still says something happened there.
    /// </summary>
    public static MapSign Rehydrate(
        Guid id,
        string? key,
        string? name,
        GeoPoint position,
        DateTimeOffset placedAt,
        string? placedBy,
        bool isSuspected,
        bool isAcute,
        int rotation)
    {
        ArgumentNullException.ThrowIfNull(position);
        return new MapSign(
            id,
            Capped(key, MaxKeyLength) ?? UnknownKey,
            Capped(name, MaxNameLength) ?? UnknownName,
            position,
            placedAt,
            placedBy ?? string.Empty)
        {
            IsSuspected = isSuspected,
            IsAcute = isAcute,
            Rotation = WithinOneTurn(rotation),
        };
    }

    public MapSign WithPosition(GeoPoint position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return this with { Position = position };
    }

    /// <summary>The sign with the given marks, turned by some degrees; null leaves one as it is.</summary>
    public MapSign With(bool? isSuspected, bool? isAcute, int? turnBy) => this with
    {
        IsSuspected = isSuspected ?? IsSuspected,
        IsAcute = isAcute ?? IsAcute,
        Rotation = WithinOneTurn(Rotation + WithinOneTurn(turnBy ?? 0)),
    };

    private static int WithinOneTurn(int degrees) => ((degrees % 360) + 360) % 360;

    private static string? Capped(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed[..Math.Min(trimmed.Length, maxLength)].TrimEnd();
    }
}
