using LageBuch.Domain.Etb;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;

namespace LageBuch.Domain.Tests;

public class FormattingTests
{
    [Theory]
    [InlineData(1600, "1600")]
    [InlineData(-1600, "-1600")]
    [InlineData(80, "80")]
    public void A_whole_number_on_a_marker_is_ungrouped(int value, string expected) =>
        Assert.Equal(expected, Formatting.UngroupedNumber(value));

    [Theory]
    [InlineData(554.4, "554 m")]
    [InlineData(1234.6, "1235 m")]
    public void Metres_are_whole_and_ungrouped_as_a_map_labels_them(double value, string expected) =>
        Assert.Equal(expected, Formatting.Metres(value));

    [Theory]
    [InlineData(515.4, "515 m")]
    [InlineData(999.4, "999 m")]
    [InlineData(999.5, "1,0 km")]
    [InlineData(1449, "1,4 km")]
    [InlineData(3000, "3,0 km")]
    public void A_distance_switches_to_kilometres_at_one(double metres, string expected) =>
        Assert.Equal(expected, Formatting.Distance(metres));

    [Fact]
    public void A_height_has_one_decimal_with_a_German_comma() =>
        Assert.Equal("554,6 m", Formatting.Height(554.62));

    [Theory]
    [InlineData(0.3, "0,3 °C")]
    [InlineData(-4.26, "-4,3 °C")]
    [InlineData(12, "12,0 °C")]
    public void A_temperature_has_one_decimal_with_a_German_comma(double celsius, string expected) =>
        Assert.Equal(expected, Formatting.Celsius(celsius));

    [Theory]
    [InlineData(10.1, "10 km/h")]
    [InlineData(15.8, "16 km/h")]
    [InlineData(0.4, "0 km/h")]
    public void A_speed_is_in_whole_kilometres_per_hour(double kmh, string expected) =>
        Assert.Equal(expected, Formatting.Speed(kmh));

    [Theory]
    [InlineData(4576, "4,6 km")]
    [InlineData(21825, "21,8 km")]
    public void A_distance_is_in_kilometres_to_a_tenth(double metres, string expected) =>
        Assert.Equal(expected, Formatting.Kilometres(metres));

    [Fact]
    public void Precipitation_has_one_decimal_in_millimetres() =>
        Assert.Equal("1,2 mm", Formatting.Millimetres(1.23));

    [Fact]
    public void Day_and_time_leave_out_the_year()
    {
        var t = new DateTimeOffset(2026, 11, 5, 23, 0, 0, TimeSpan.FromHours(1));
        Assert.Equal("05.11. 23:00", Formatting.DayAndTime(t));
    }

    [Theory]
    [InlineData(15.2, "+15 m")]
    [InlineData(-5, "−5 m")]
    [InlineData(0.3, "±0 m")]
    [InlineData(-0.4, "±0 m")]
    public void A_height_difference_carries_its_sign(double metres, string expected) =>
        Assert.Equal(expected, Formatting.HeightDifference(metres));

    [Fact]
    public void Timestamp_uses_german_day_first_format()
    {
        var t = new DateTimeOffset(2026, 6, 22, 9, 5, 0, TimeSpan.FromHours(2));
        Assert.Equal("22.06.2026 09:05", Formatting.Timestamp(t));
    }

    [Fact]
    public void TimeOfDay_is_clock_time_only()
    {
        var t = new DateTimeOffset(2026, 6, 22, 9, 5, 0, TimeSpan.FromHours(2));
        Assert.Equal("09:05", Formatting.TimeOfDay(t));
    }

    [Theory]
    [InlineData(180, "Geräteuhr geht 3 min nach")]
    [InlineData(-180, "Geräteuhr geht 3 min vor")]
    [InlineData(45, "Geräteuhr geht 45 s nach")]
    [InlineData(-59, "Geräteuhr geht 59 s vor")]
    [InlineData(90, "Geräteuhr geht 2 min nach")]
    [InlineData(3600, "Geräteuhr geht 60 min nach")]
    public void ClockSkew_says_which_way_this_devices_clock_is_off(int hostAheadSeconds, string expected)
    {
        Assert.Equal(expected, Formatting.ClockSkew(TimeSpan.FromSeconds(hostAheadSeconds)));
    }

    [Theory]
    [InlineData(IncidentState.Open, "Offen")]
    [InlineData(IncidentState.Closed, "Abgeschlossen")]
    public void State_is_german(IncidentState state, string expected)
    {
        Assert.Equal(expected, Formatting.State(state));
    }

    [Fact]
    public void OrDash_returns_dash_for_blank()
    {
        Assert.Equal("—", Formatting.OrDash(null));
        Assert.Equal("—", Formatting.OrDash("  "));
        Assert.Equal("EL", Formatting.OrDash("EL"));
    }

    [Theory]
    [InlineData("Hauptstr. 12", "FFB", "Hauptstr. 12, FFB")]
    [InlineData("Hauptstr. 12", null, "Hauptstr. 12")]
    [InlineData(null, "FFB", "FFB")]
    [InlineData("  ", "FFB", "FFB")]
    [InlineData(null, null, null)]
    [InlineData(" ", "", null)]
    public void Address_joins_the_non_blank_parts_and_is_null_when_both_are_blank(string? street, string? district, string? expected)
    {
        Assert.Equal(expected, Formatting.Address(street, district));
    }

    [Theory]
    [InlineData("Hauptstr.", "12", "82256", "Fürstenfeldbruck", "Puch", "Hauptstr. 12, Puch, 82256 Fürstenfeldbruck")]
    [InlineData("Hauptstr.", "12", null, "Fürstenfeldbruck", null, "Hauptstr. 12, Fürstenfeldbruck")]
    [InlineData(null, null, "82256", null, null, "82256")]
    [InlineData(null, "12", null, null, null, "12")]
    [InlineData(" Hauptstr. ", " ", " ", " Dachau ", null, "Hauptstr., Dachau")]
    [InlineData(null, null, null, null, null, null)]
    public void Address_joins_street_and_house_number_then_ortsteil_then_plz_and_ort(
        string? street, string? houseNumber, string? postalCode, string? place, string? district, string? expected)
    {
        Assert.Equal(expected, Formatting.Address(street, district, houseNumber, postalCode, place));
    }

    [Fact]
    public void StreetAddress_is_street_and_house_number_without_ortsteil_plz_or_ort()
    {
        var incident = Incident.Start(new FixedClock(DateTimeOffset.UnixEpoch), new SessionOperator("Muster"));
        incident.SetAddress("Buchenauerstraße", "Puch", houseNumber: "12", postalCode: "82256", place: "Fürstenfeldbruck");

        Assert.Equal("Buchenauerstraße 12", Formatting.StreetAddress(incident));
    }

    [Fact]
    public void StreetAddress_without_a_street_falls_back_to_the_rest_of_the_address()
    {
        var incident = Incident.Start(new FixedClock(DateTimeOffset.UnixEpoch), new SessionOperator("Muster"));
        incident.SetAddress(null, "Puch", houseNumber: "12", place: "Fürstenfeldbruck");

        Assert.Equal("12, Puch, Fürstenfeldbruck", Formatting.StreetAddress(incident));
    }

    [Fact]
    public void StreetAddress_is_null_without_an_address()
    {
        var incident = Incident.Start(new FixedClock(DateTimeOffset.UnixEpoch), new SessionOperator("Muster"));

        Assert.Null(Formatting.StreetAddress(incident));
    }

    public static TheoryData<TaskImportance, string> ImportanceLabels => new()
    {
        { TaskImportance.High, "Hoch" },
        { TaskImportance.Medium, "Mittel" },
        { TaskImportance.Low, "Niedrig" },
    };

    public static TheoryData<TaskUrgency, string> UrgencyLabels => new()
    {
        { TaskUrgency.High, "Hoch" },
        { TaskUrgency.Medium, "Mittel" },
        { TaskUrgency.Low, "Niedrig" },
    };

    [Theory]
    [MemberData(nameof(ImportanceLabels))]
    public void Level_importance_is_german(TaskImportance importance, string expected)
    {
        Assert.Equal(expected, Formatting.Level(importance));
    }

    [Fact]
    public void Level_importance_rows_cover_every_enum_member()
    {
        var covered = ImportanceLabels.Select(row => (TaskImportance)row[0]);
        Assert.Equal(Enum.GetValues<TaskImportance>().Order(), covered.Order());
    }

    [Theory]
    [MemberData(nameof(UrgencyLabels))]
    public void Level_urgency_is_german(TaskUrgency urgency, string expected)
    {
        Assert.Equal(expected, Formatting.Level(urgency));
    }

    [Fact]
    public void Level_urgency_rows_cover_every_enum_member()
    {
        var covered = UrgencyLabels.Select(row => (TaskUrgency)row[0]);
        Assert.Equal(Enum.GetValues<TaskUrgency>().Order(), covered.Order());
    }

    [Fact]
    public void EtbPriorVersion_of_a_text_correction_is_the_quoted_text_alone()
    {
        var op = new SessionOperator("Müller");
        var at = new DateTimeOffset(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));
        var entry = EtbEntry.Create(at, EtbDirection.Incoming, "Lage", op, from: "Florian 1/44")
            .WithEdit("Lage korrigiert", "Florian 1/44", null, op, at.AddMinutes(1));

        Assert.Equal("„Lage“", Formatting.EtbPriorVersion(entry, 0));
    }

    [Fact]
    public void EtbPriorVersion_of_an_edit_of_von_names_the_prior_pair_with_a_dash_for_none()
    {
        var op = new SessionOperator("Müller");
        var at = new DateTimeOffset(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));
        var entry = EtbEntry.Create(at, EtbDirection.Incoming, "Lage", op, from: "Florian 1/44")
            .WithEdit("Lage", "Florian 1/46", null, op, at.AddMinutes(1));

        Assert.Equal("Von Florian 1/44 an —, „Lage“", Formatting.EtbPriorVersion(entry, 0));
    }

    // #1106: a time a damaged file no longer gives must never read as the year 1.
    [Fact]
    public void An_unreadable_time_says_so_in_every_format()
    {
        string[] shown =
        [
            Formatting.Timestamp(UnreadableTime.Value),
            Formatting.Date(UnreadableTime.Value),
            Formatting.DayAndTime(UnreadableTime.Value),
            Formatting.TimeOfDay(UnreadableTime.Value),
        ];

        Assert.All(shown, text => Assert.Equal("Zeit unlesbar", text));
    }

    [Fact]
    public void A_time_beside_the_marker_is_printed_as_it_is() =>
        Assert.Equal("01.01.0001 00:01", Formatting.Timestamp(UnreadableTime.Value.AddMinutes(1)));
}
