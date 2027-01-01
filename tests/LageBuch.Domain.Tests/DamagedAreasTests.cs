namespace LageBuch.Domain.Tests;

// #1106: what a damaged Einsatzdatei could not give is named on the Einsatz.
public sealed class DamagedAreasTests
{
    [Fact]
    public void The_damaged_areas_are_kept_as_they_were_read() =>
        Assert.Equal(["ETB", "Atemschutz"], Rehydrate(["ETB", "Atemschutz"]).DamagedAreas);

    [Fact]
    public void An_Einsatz_read_in_full_has_none() => Assert.Empty(Rehydrate(null).DamagedAreas);

    private static Incident Rehydrate(IReadOnlyList<string>? damagedAreas) =>
        Incident.Rehydrate(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1)),
            IncidentState.Open,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            damagedAreas: damagedAreas);
}
