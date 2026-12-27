using System.Diagnostics.CodeAnalysis;
using LageBuch.Domain;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.Sqlite;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence.Tests;

public sealed class MapSignRoundTripTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;

    private string Path_ => Path.Join(_dir, "einsatz.lagebuch");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Placed_signs_survive_save_and_load_in_order()
    {
        var incident = IncidentWithSigns();

        IncidentRepository.Save(Path_, incident);
        IncidentRepository.Save(Path_, incident);
        var loaded = IncidentRepository.Load(Path_);

        Assert.Equal(incident.MapSigns, loaded.MapSigns);
        Assert.Equal(["Einbahnstraßenregelung", "Vollbrand"], loaded.MapSigns.Select(s => s.Name));
        Assert.Equal((true, true, 45), (loaded.MapSigns[0].IsSuspected, loaded.MapSigns[0].IsAcute, loaded.MapSigns[0].Rotation));
    }

    [Theory]
    [InlineData("id = 'kein-guid'")]
    [InlineData("position_lat = 400")]
    [InlineData("position_lon = 'dort drüben'")]
    public void A_row_without_a_readable_id_or_place_is_dropped_not_the_Einsatz(string tamper)
    {
        IncidentRepository.Save(Path_, IncidentWithSigns());
        Tamper($"UPDATE map_signs SET {tamper} WHERE ordinal = 0;");

        Assert.Equal("Vollbrand", Assert.Single(IncidentRepository.Load(Path_).MapSigns).Name);
    }

    [Fact]
    public void A_sign_of_a_later_release_keeps_its_name()
    {
        IncidentRepository.Save(Path_, IncidentWithSigns());
        Tamper("UPDATE map_signs SET sign_key = 'gibt-es-noch-nicht', name = 'Neues Zeichen' WHERE ordinal = 0;");

        var sign = IncidentRepository.Load(Path_).MapSigns[0];

        Assert.Equal(("gibt-es-noch-nicht", "Neues Zeichen"), (sign.Key, sign.Name));
    }

    private static Incident IncidentWithSigns()
    {
        var clock = new FixedTestClock();
        var op = new SessionOperator("Muster", "FFB 12/1");
        var incident = Incident.Start(clock, op);
        var sign = incident.AddMapSign(clock, op, "einbahnstrasse", "Einbahnstraßenregelung", new GeoPoint(48.1785, 11.2555));
        incident.ChangeMapSign(clock, op, sign.Id, isSuspected: true, isAcute: true, rotation: 45);
        incident.AddMapSign(clock, op, "vollbrand", "Vollbrand", new GeoPoint(48.17633, 11.25881));
        return incident;
    }

    [SuppressMessage("Security", "CA2100", Justification = "Test-only: the statement is built from this test's own constants to play a hostile file.")]
    private void Tamper(string sql)
    {
        using var cn = SqliteConnectionFactory.OpenExisting(Path_);
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private sealed class FixedTestClock : IClock
    {
        public DateTimeOffset Now => new(2026, 12, 27, 14, 32, 0, TimeSpan.FromHours(1));
    }
}
