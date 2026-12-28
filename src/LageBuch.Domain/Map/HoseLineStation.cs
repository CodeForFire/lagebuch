namespace LageBuch.Domain.Map;

/// <summary>What stands at a point of a Schlauchstrecke. The numbers are stored and sent; never renumber them.</summary>
public enum HoseLineStationKind
{
    /// <summary>The Wasserentnahme, where the line begins.</summary>
    Intake = 0,

    /// <summary>A Verstärkerpumpe on the way.</summary>
    Pump = 1,

    /// <summary>The Wasserabgabe, where the line ends.</summary>
    Outlet = 2,
}

/// <summary>One station of a Schlauchstrecke: how far along the line it stands, and its height above NHN when known.</summary>
public sealed record HoseLineStation(HoseLineStationKind Kind, string Name, double DistanceMetres, double? HeightMetres);
