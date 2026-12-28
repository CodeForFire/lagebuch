using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain.Tests;

public class HoseLineTests
{
    private static readonly HoseLineStation Intake = new(HoseLineStationKind.Intake, "Wasserentnahme", 0, 521);
    private static readonly HoseLineStation Pump = new(HoseLineStationKind.Pump, "Verstärkerpumpe 2", 449, 532.1);
    private static readonly HoseLineStation Outlet = new(HoseLineStationKind.Outlet, "Wasserabgabe", 1635, 533.5);

    [Fact]
    public void A_line_keeps_its_figures_and_counts_only_the_pumps()
    {
        var line = HoseLine.Create(1635, 12.5, [Intake, Pump, Outlet]);

        Assert.Equal(1635, line.LengthMetres, precision: 3);
        Assert.Equal(1, line.PumpCount);
        Assert.Equal([Intake, Pump, Outlet], line.Stations);
    }

    [Fact]
    public void Two_lines_with_the_same_stations_are_equal()
    {
        var line = HoseLine.Create(1635, 12.5, [Intake, Pump, Outlet]);

        Assert.Equal(line, HoseLine.Create(1635, 12.5, [Intake, Pump, Outlet]));
        Assert.Equal(line.GetHashCode(), HoseLine.Create(1635, 12.5, [Intake, Pump, Outlet]).GetHashCode());
        Assert.NotEqual(line, HoseLine.Create(1635, 12.5, [Intake, Pump with { DistanceMetres = 450 }, Outlet]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1_000_001)]
    public void A_length_no_hose_has_is_refused(double length)
    {
        Assert.Null(HoseLine.TryCreate(length, null, [Intake, Outlet with { DistanceMetres = 0 }]));
        Assert.Throws<ArgumentException>(() => HoseLine.Create(length, null, [Intake, Outlet with { DistanceMetres = 0 }]));
    }

    public static TheoryData<string> BrokenStations => ["none", "one", "null", "order", "past", "nan", "height", "blank", "long", "twoIntakes", "noOutlet", "kind", "many"];

    [Theory]
    [MemberData(nameof(BrokenStations))]
    public void Stations_that_do_not_run_from_Entnahme_to_Abgabe_are_refused(string how)
    {
        IReadOnlyList<HoseLineStation?>? stations = how switch
        {
            "none" => null,
            "one" => [Intake],
            "null" => [Intake, null, Outlet],
            "order" => [Intake, Pump with { DistanceMetres = 900 }, Pump, Outlet],
            "past" => [Intake, Outlet with { DistanceMetres = 1636 }],
            "nan" => [Intake, Pump with { DistanceMetres = double.NaN }, Outlet],
            "height" => [Intake, Pump with { HeightMetres = double.NegativeInfinity }, Outlet],
            "blank" => [Intake, Pump with { Name = " " }, Outlet],
            "long" => [Intake, Pump with { Name = new string('x', HoseLine.MaxNameLength + 1) }, Outlet],
            "twoIntakes" => [Intake, Intake, Outlet],
            "noOutlet" => [Intake, Pump],
            "kind" => [Intake, Pump with { Kind = (HoseLineStationKind)9 }, Outlet],
            _ => [Intake, .. Enumerable.Repeat(Pump, HoseLine.MaxStations - 1), Outlet],
        };

        Assert.Null(HoseLine.TryCreate(1635, 12.5, stations));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(20_001)]
    public void A_height_difference_off_the_earth_is_refused(double difference) =>
        Assert.Null(HoseLine.TryCreate(1635, difference, [Intake, Outlet]));

    [Fact]
    public void Importing_a_Schlauchstrecke_records_its_figures_in_the_ETB()
    {
        var clock = new FixedClock(new(2026, 12, 28, 16, 20, 0, TimeSpan.FromHours(1)));
        var op = new SessionOperator("Muster", "FFB 12/1");
        var incident = Incident.Start(clock, op);
        var line = HoseLine.Create(1634.6, 12.5, [Intake, Pump, Pump with { DistanceMetres = 968 }, Outlet with { DistanceMetres = 1634.6 }]);

        var overlay = incident.AddMapOverlay(
            clock, op, Guid.NewGuid(), Guid.NewGuid(), "strecke.gpx", "application/gpx+xml", 10, new MapOverlaySummary("Strecke Nord", 1, null, null, HoseLine: line));

        Assert.Equal(line, overlay.HoseLine);
        Assert.Equal("Kartenebene importiert: Strecke Nord (Schlauchstrecke 1.635 m, +12,5 m, 2 Verstärkerpumpen)", incident.Journal[^1].Text);
    }

    [Fact]
    public void A_picture_is_never_a_Schlauchstrecke()
    {
        var line = HoseLine.Create(1635, 12.5, [Intake, Outlet]);
        var box = new GeoBox(11.24, 48.17, 11.26, 48.18);

        Assert.Throws<ArgumentException>(() => MapOverlay.Create(
            Guid.NewGuid(), Guid.NewGuid(), new MapOverlaySummary("x", 1, null, null, MapOverlayKind.Raster, box, null, line), default, "Muster"));
        Assert.Null(MapOverlay.Rehydrate(
            Guid.NewGuid(), Guid.NewGuid(), "x", default, "Muster", 1, null, null, MapOverlayKind.Raster, box, null, line).HoseLine);
    }

    [Theory]
    [InlineData(12.5, "+12,5 m")]
    [InlineData(-3, "−3,0 m")]
    [InlineData(0.04, "±0 m")]
    [InlineData(-0.04, "±0 m")]
    public void A_height_difference_reads_to_a_tenth(double metres, string text) =>
        Assert.Equal(text, Formatting.PreciseHeightDifference(metres));

    [Fact]
    public void The_figures_leave_out_what_the_recording_lacks()
    {
        Assert.Equal("1.635 m", Formatting.HoseLineFigures(HoseLine.Create(1635, null, [Intake, Outlet]), " · "));
        Assert.Equal("1.635 m · +12,5 m · 1 Verstärkerpumpe", Formatting.HoseLineFigures(HoseLine.Create(1635, 12.5, [Intake, Pump, Outlet]), " · "));
    }
}
