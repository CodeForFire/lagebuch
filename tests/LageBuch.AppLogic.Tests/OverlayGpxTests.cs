using System.Text;
using LageBuch.AppLogic.Services.Map;
using LageBuch.Domain.Map;
using static LageBuch.AppLogic.Tests.GpxFixtures;

namespace LageBuch.AppLogic.Tests;

public class OverlayGpxTests
{
    private const double Thousandth = 111.195;

    private static OverlayData Parse(string gpx)
    {
        Assert.True(OverlayGpx.TryParse(Utf8(gpx), out var data, out var error), error);
        return data;
    }

    private static Domain.Map.HoseLine HoseOf(OverlayData data)
    {
        Assert.NotNull(data.HoseLine);
        return data.HoseLine;
    }

    private static string Refused(string gpx)
    {
        Assert.False(OverlayGpx.TryParse(Utf8(gpx), out _, out var error));
        return error;
    }

    [Fact]
    public void A_Schlauchstrecke_gets_its_length_height_difference_and_stations_along_the_line()
    {
        var data = Parse(HoseLine());

        var line = HoseOf(data);
        Assert.Equal("Strecke Nord", data.Name);
        Assert.Equal(10 * Thousandth, line.LengthMetres, tolerance: 0.1);
        Assert.Equal(12.5, Assert.NotNull(line.HeightDifferenceMetres), precision: 6);
        Assert.Equal(["Wasserentnahme", "Verstärkerpumpe 2", "Verstärkerpumpe 3", "Wasserabgabe"], line.Stations.Select(s => s.Name));
        Assert.Equal(2, line.PumpCount);

        // Between two recorded spots, not at the nearer one.
        Assert.Equal(3.5 * Thousandth, line.Stations[1].DistanceMetres, tolerance: 0.1);
        Assert.Equal(7 * Thousandth, line.Stations[2].DistanceMetres, tolerance: 0.1);
    }

    [Fact]
    public void Its_shapes_are_the_hose_line_and_its_numbered_stations()
    {
        var data = Parse(HoseLine());

        var shapes = Assert.Single(data.Frames).Shapes;
        Assert.True(shapes[0].IsHoseLine);
        Assert.Equal(OverlayShapeKind.Line, shapes[0].Kind);
        Assert.Equal(
            [(HoseLineStationKind.Intake, 1), (HoseLineStationKind.Pump, 2), (HoseLineStationKind.Pump, 3), (HoseLineStationKind.Outlet, 4)],
            shapes.Select(s => s.Station).OfType<OverlayStation>().Select(s => (s.Kind, s.Number)));
    }

    [Fact]
    public void A_line_driven_from_the_Abgabe_back_counts_from_the_Entnahme()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserabgabe") + Wpt(0, 0.002, "Verstärkerpumpe 3") + Wpt(0, 0.007, "Verstärkerpumpe 2") + Wpt(0, 0.01, "Wasserentnahme")
            + Track("x", [(0, 0), (0, 0.005), (0, 0.01)])));

        var stations = HoseOf(data).Stations;
        Assert.Equal(["Wasserentnahme", "Verstärkerpumpe 2", "Verstärkerpumpe 3", "Wasserabgabe"], stations.Select(s => s.Name));
        Assert.Equal(3 * Thousandth, stations[1].DistanceMetres, tolerance: 0.1);
    }

    // Out 500 m along a road, and back on its other side: pump 2 stands on the way out, pump 3 on the way back.
    [Fact]
    public void On_a_line_that_doubles_back_each_station_stands_on_its_own_pass()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0.00001, 0.002, "Verstärkerpumpe 2") + Wpt(0.00002, 0.001, "Verstärkerpumpe 3") + Wpt(0.00002, 0.0005, "Wasserabgabe")
            + Track("x", [(0, 0), (0, 0.001), (0, 0.002), (0, 0.003), (0, 0.004), (0, 0.005), (0.00002, 0.005), (0.00002, 0.004), (0.00002, 0.003), (0.00002, 0.002), (0.00002, 0.001), (0.00002, 0.0005)])));

        var stations = HoseOf(data).Stations;
        Assert.Equal(2 * Thousandth, stations[1].DistanceMetres, tolerance: 1);
        Assert.Equal(9 * Thousandth, stations[2].DistanceMetres, tolerance: 5);
    }

    // Pump 3 stands by the way out too, but the line has passed that spot before it reaches pump 2.
    [Fact]
    public void A_station_never_stands_on_a_stretch_the_line_has_already_passed()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0, 0.008, "Verstärkerpumpe 2") + Wpt(0.0002, 0.002, "Verstärkerpumpe 3") + Wpt(0.0005, 0, "Wasserabgabe")
            + Track("x", [(0, 0), (0, 0.01), (0.0005, 0.01), (0.0005, 0)])));

        var stations = HoseOf(data).Stations;
        Assert.Equal(8 * Thousandth, stations[1].DistanceMetres, tolerance: 0.1);
        Assert.Equal(18.5 * Thousandth, stations[2].DistanceMetres, tolerance: 0.1);
    }

    [Fact]
    public void A_station_stays_on_the_first_pass_when_a_separate_later_one_is_slightly_nearer()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0.000015, 0.002, "Verstärkerpumpe 2") + Wpt(0.00002, 0.0005, "Wasserabgabe")
            + Track("x", [(0, 0), (0, 0.005), (0.00002, 0.005), (0.00002, 0.0005)])));

        Assert.Equal(2 * Thousandth, HoseOf(data).Stations[1].DistanceMetres, tolerance: 0.1);
    }

    // Standing still, a recorder writes the same spot twice.
    [Fact]
    public void A_spot_recorded_twice_does_not_stop_the_search_short_of_the_station()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0.0004, 0.002, "Verstärkerpumpe 2") + Wpt(0, 0.01, "Wasserabgabe")
            + Track("x", [(0, 0), (0, 0.0019), (0, 0.0019), (0, 0.01)])));

        Assert.Equal(2 * Thousandth, HoseOf(data).Stations[1].DistanceMetres, tolerance: 0.1);
    }

    [Fact]
    public void Pumps_listed_from_the_Entnahme_keep_their_order_on_a_line_driven_from_the_Abgabe()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0, 0.0035, "Verstärkerpumpe 2") + Wpt(0, 0.007, "Verstärkerpumpe 3") + Wpt(0, 0.01, "Wasserabgabe")
            + Track("x", [(0, 0.01), (0, 0.005), (0, 0)])));

        var stations = HoseOf(data).Stations;
        Assert.Equal(["Wasserentnahme", "Verstärkerpumpe 2", "Verstärkerpumpe 3", "Wasserabgabe"], stations.Select(s => s.Name));
        Assert.Equal(3.5 * Thousandth, stations[1].DistanceMetres, tolerance: 0.1);
    }

    [Fact]
    public void A_name_written_in_several_pieces_is_read_whole()
    {
        var data = Parse(HoseLine("AB<![CDATA[CD]]><!-- x -->EF").Replace("Wasserentnahme", "Wasser<![CDATA[entnahme]]>", StringComparison.Ordinal));

        Assert.Equal("ABCDEF", data.Name);
        Assert.Equal("Wasserentnahme", HoseOf(data).Stations[0].Name);
    }

    [Fact]
    public void Without_heights_there_is_no_height_difference()
    {
        var data = Parse(Gpx(Wpt(0, 0, "Wasserentnahme") + Wpt(0, 0.01, "Wasserabgabe") + Track("x", [(0, 0), (0, 0.01)])));

        Assert.Null(HoseOf(data).HeightDifferenceMetres);
    }

    [Fact]
    public void Stations_without_heights_take_them_from_the_ends_of_the_track()
    {
        var data = Parse(Gpx(Wpt(0, 0, "Wasserentnahme") + Wpt(0, 0.01, "Wasserabgabe", 530) + Track("x", [(0, 0), (0, 0.01)], 520)));

        Assert.Equal(10, Assert.NotNull(HoseOf(data).HeightDifferenceMetres), precision: 6);
    }

    [Fact]
    public void A_waypoint_that_is_no_station_stays_a_plain_named_point()
    {
        var data = Parse(HoseLine().Replace("<trk>", Wpt(0, 0.004, "Hydrant") + "<trk>", StringComparison.Ordinal));

        Assert.NotNull(data.HoseLine);
        var hydrant = data.Frames[0].Shapes[^1];
        Assert.Equal("Hydrant", hydrant.Label);
        Assert.Null(hydrant.Station);
    }

    [Theory]
    [InlineData("Start", "Wasserabgabe", 0.01)]
    [InlineData("Wasserentnahme", "Ziel", 0.01)]
    [InlineData("Wasserentnahme", "Wasserabgabe", 0.02)] // more than a kilometre off the line
    public void Any_other_track_is_a_plain_line_with_named_points(string first, string last, double lastLongitude)
    {
        var data = Parse(Gpx(Wpt(0, 0, first) + Wpt(0, lastLongitude, last) + Track("x", [(0, 0), (0, 0.01)])));

        Assert.Null(data.HoseLine);
        var shapes = data.Frames[0].Shapes;
        Assert.False(shapes[0].IsHoseLine);
        Assert.Equal([null, first, last], shapes.Select(s => s.Label));
        Assert.All(shapes, s => Assert.Null(s.Station));
    }

    [Fact]
    public void A_recording_with_a_gap_is_no_Schlauchstrecke()
    {
        var data = Parse(Gpx(
            Wpt(0, 0, "Wasserentnahme") + Wpt(0, 0.01, "Wasserabgabe")
            + "<trk>" + Segment([(0, 0), (0, 0.002)]) + Segment([(0, 0.008), (0, 0.01)]) + "</trk>"));

        Assert.Null(data.HoseLine);
        Assert.Equal(2, data.Frames[0].Shapes.Count(s => s.Kind == OverlayShapeKind.Line));
    }

    [Fact]
    public void A_route_in_GPX_1_0_reads_too()
    {
        var data = Parse(Gpx("<name>Datei</name><rte><rtept lat=\"48\" lon=\"11\"/><rtept lat=\"48.1\" lon=\"11.1\"/></rte>", "1.0"));

        Assert.Equal("Datei", data.Name);
        Assert.Equal(2, data.Frames[0].Shapes[0].Parts[0].Count);
    }

    [Fact]
    public void Nothing_inside_an_extension_is_read()
    {
        var data = Parse(Gpx("<wpt lat=\"48\" lon=\"11\"><name>A</name><extensions><name>B</name><wpt lat=\"999\" lon=\"0\"/></extensions></wpt>"));

        Assert.Equal("A", Assert.Single(data.Frames[0].Shapes).Label);
    }

    [Fact]
    public void A_file_with_a_byte_order_mark_reads()
    {
        Assert.True(OverlayGpx.TryParse([.. Encoding.UTF8.GetPreamble(), .. Utf8(HoseLine())], out _, out _));
        Assert.True(OverlayGpx.TryParse([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(HoseLine().Replace("utf-8", "utf-16", StringComparison.Ordinal))], out _, out _));
    }

    [Fact]
    public void A_long_name_is_cut() =>
        Assert.Equal(new string('x', Domain.Map.HoseLine.MaxNameLength), Parse(HoseLine(new string('x', 5000))).Name);

    [Theory]
    [InlineData("")]
    [InlineData("kein XML")]
    [InlineData("<gpx><wpt lat=\"48\" lon=\"11\">")]
    [InlineData("<kml/>")]
    [InlineData("<gpx><wpt lat=\"91\" lon=\"11\"/></gpx>")]
    [InlineData("<gpx><wpt lat=\"NaN\" lon=\"11\"/></gpx>")]
    [InlineData("<gpx><wpt lat=\"1e999\" lon=\"11\"/></gpx>")]
    [InlineData("<gpx><wpt lon=\"11\"/></gpx>")]
    public void What_is_no_valid_GPX_is_refused(string text) =>
        Assert.Equal(OverlayGpx.InvalidMessage, Refused(text));

    [Theory]
    [InlineData("<gpx/>")]
    [InlineData("<gpx><trk><trkseg><trkpt lat=\"48\" lon=\"11\"/></trkseg></trk></gpx>")]
    public void A_file_with_nothing_to_draw_says_so(string text) =>
        Assert.Equal(OverlayGeoJson.EmptyMessage, Refused(text));

    [Fact]
    public void An_entity_bomb_is_refused_before_it_unfolds() =>
        Assert.Equal(OverlayGpx.InvalidMessage, Refused(
            "<!DOCTYPE gpx [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;\">]><gpx><wpt lat=\"48\" lon=\"11\"><name>&b;</name></wpt></gpx>"));

    [Fact]
    public void An_external_entity_is_never_fetched() =>
        Assert.Equal(OverlayGpx.InvalidMessage, Refused(
            "<!DOCTYPE gpx [<!ENTITY x SYSTEM \"file:///etc/hostname\">]><gpx><wpt lat=\"48\" lon=\"11\"><name>&x;</name></wpt></gpx>"));

    [Fact]
    public void Endless_nesting_is_refused() =>
        Assert.Equal(OverlayGpx.InvalidMessage, Refused("<gpx>" + string.Concat(Enumerable.Repeat("<a>", 100_000))));

    // The names of all open elements are joined for every element inside them: one long name around
    // many small elements would be copied again for each.
    [Fact]
    public void A_long_element_name_around_many_elements_is_refused()
    {
        var name = new string('a', 100_000);

        Assert.Equal(OverlayGpx.InvalidMessage, Refused(
            $"<gpx><wpt lat=\"48\" lon=\"11\"/><{name}>" + string.Concat(Enumerable.Repeat("<b/>", 1_000)) + $"</{name}></gpx>"));
    }

    [Fact]
    public void An_element_name_of_the_longest_length_read_is_no_reason_to_refuse() =>
        Assert.Single(Parse(Gpx($"<wpt lat=\"48\" lon=\"11\"/><{new string('a', OverlayGpx.MaxElementNameLength)}/>")).Frames[0].Shapes);

    [Fact]
    public void Too_many_points_are_refused() =>
        Assert.Equal(OverlayGeoJson.TooManyPointsMessage, Refused(
            "<gpx><trk><trkseg>" + string.Concat(Enumerable.Repeat("<trkpt lat=\"1\" lon=\"1\"/>", OverlayGeoJson.MaxPoints + 1)) + "</trkseg></trk></gpx>"));

    [Theory]
    [InlineData("<wpt lat=\"1\" lon=\"1\"/>")]
    [InlineData("<rte/>")]
    public void Too_many_shapes_are_refused(string shape) =>
        Assert.Equal(OverlayGeoJson.TooManyShapesMessage, Refused("<gpx>" + string.Concat(Enumerable.Repeat(shape, OverlayGeoJson.MaxShapes + 1)) + "</gpx>"));

    [Fact]
    public void More_pumps_than_a_line_carries_leave_a_plain_track()
    {
        var pumps = string.Concat(Enumerable.Range(2, Domain.Map.HoseLine.MaxStations).Select(i => Wpt(0, 0.005, $"Verstärkerpumpe {i}")));

        Assert.Null(Parse(Gpx(Wpt(0, 0, "Wasserentnahme") + pumps + Wpt(0, 0.01, "Wasserabgabe") + Track("x", [(0, 0), (0, 0.01)]))).HoseLine);
    }
}
