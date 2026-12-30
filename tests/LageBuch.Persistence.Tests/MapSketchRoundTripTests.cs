using System.Diagnostics.CodeAnalysis;
using LageBuch.Domain;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.Sqlite;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence.Tests;

public sealed class MapSketchRoundTripTests : IDisposable
{
    private static readonly GeoPoint[] Triangle = [new(48.1785, 11.2555), new(48.17633, 11.25881), new(-0.000001, -179.123456789)];

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;

    private string Path_ => Path.Join(_dir, "einsatz.lagebuch");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Every_field_of_a_sketch_survives_saving_and_loading()
    {
        var incident = IncidentWithSketches();

        IncidentRepository.Save(Path_, incident);
        IncidentRepository.Save(Path_, incident);
        var loaded = IncidentRepository.Load(Path_).MapSketches;

        Assert.Equal(["rettungsweg", "gefahrenbereich"], loaded.Select(s => s.Key));
        foreach (var (before, after) in incident.MapSketches.Zip(loaded))
        {
            Assert.Equal((before.Id, before.Name, before.Label, before.IsArea), (after.Id, after.Name, after.Label, after.IsArea));
            Assert.Equal(before.Points, after.Points);
            Assert.Equal((before.DrawnAt, before.DrawnBy), (after.DrawnAt, after.DrawnBy));
            Assert.Equal((before.IsPlanned, before.IsReversed, before.HasArrows), (after.IsPlanned, after.IsReversed, after.HasArrows));
        }
    }

    [Theory]
    [InlineData("is_planned", true, false, false)]
    [InlineData("is_reversed", false, true, false)]
    [InlineData("has_arrows", false, false, true)]
    public void Each_mark_has_its_own_column(string column, bool isPlanned, bool isReversed, bool hasArrows)
    {
        IncidentRepository.Save(Path_, IncidentWithSketches());
        Tamper("UPDATE map_sketches SET is_planned = 0, is_reversed = 0, has_arrows = 0;");
        Tamper($"UPDATE map_sketches SET {column} = 1;");

        var sketch = IncidentRepository.Load(Path_).MapSketches[0];

        Assert.Equal((isPlanned, isReversed, hasArrows), (sketch.IsPlanned, sketch.IsReversed, sketch.HasArrows));
    }

    [Theory]
    [InlineData("id = 'kein-guid'")]
    [InlineData("points = 'x'")]
    [InlineData("points = 'null'")]
    [InlineData("points = '{}'")]
    [InlineData("points = '[[48,11]]'")]
    [InlineData("points = '[[999,11],[48,11]]'")]
    [InlineData("points = '[[48],[48,11]]'")]
    [InlineData("points = '[null,[48,11]]'")]
    [InlineData("points = '[[48,11],[\"a\",\"b\"]]'")]
    public void A_damaged_sketch_costs_only_that_sketch(string tamper)
    {
        IncidentRepository.Save(Path_, IncidentWithSketches());
        Tamper($"UPDATE map_sketches SET {tamper} WHERE ordinal = 0;");

        Assert.Equal("gefahrenbereich", Assert.Single(IncidentRepository.Load(Path_).MapSketches).Key);
    }

    [Fact]
    public void A_bad_point_costs_that_point_where_enough_are_left()
    {
        IncidentRepository.Save(Path_, IncidentWithSketches());
        Tamper("UPDATE map_sketches SET points = '[[48,11],[999,11],null,[49,12]]' WHERE ordinal = 0;");

        Assert.Equal([new GeoPoint(48, 11), new GeoPoint(49, 12)], IncidentRepository.Load(Path_).MapSketches[0].Points);
    }

    [Fact]
    public void The_longest_sketch_reads_back_and_an_endless_one_does_not()
    {
        var clock = new FixedTestClock();
        var op = new SessionOperator("Muster", "FFB 12/1");
        var incident = Incident.Start(clock, op);
        var points = Enumerable.Range(0, 200).Select(i => new GeoPoint(-48.12345678901234 - (i * 1e-10), -111.12345678901234 - (i * 1e-10))).ToList();
        incident.AddMapSketch(clock, op, "a", "A", false, points);
        incident.AddMapSketch(clock, op, "b", "B", false, points);
        IncidentRepository.Save(Path_, incident);
        Assert.Equal(points, IncidentRepository.Load(Path_).MapSketches[0].Points);

        Tamper("UPDATE map_sketches SET points = '[[48,11],[48,12]' || replace(hex(zeroblob(100000)), '00', ',[48,11]') || ']' WHERE ordinal = 0;");

        Assert.Equal("b", Assert.Single(IncidentRepository.Load(Path_).MapSketches).Key);
    }

    private static Incident IncidentWithSketches()
    {
        var clock = new FixedTestClock();
        var op = new SessionOperator("Muster", "FFB 12/1");
        var incident = Incident.Start(clock, op);
        var line = incident.AddMapSketch(clock, op, "rettungsweg", "Rettungsweg / Evakuierungsstrecke", false, Triangle[..2]);
        incident.ChangeMapSketch(clock, op, line.Id, "Nord", null, isPlanned: true, isReversed: true, hasArrows: true);
        incident.AddMapSketch(clock, op, "gefahrenbereich", "Gefahrenbereich", true, Triangle);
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
        public DateTimeOffset Now => new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));
    }
}
