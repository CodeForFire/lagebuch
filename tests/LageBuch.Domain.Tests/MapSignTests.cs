using LageBuch.Domain.Etb;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain.Tests;

public class MapSignTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 14, 32, 0, TimeSpan.FromHours(1));
    private static readonly GeoPoint Hauptstrasse = new(48.1785, 11.2555);
    private static readonly GeoPoint Festwiese = new(48.17633, 11.25881);

    private static (Incident Incident, FixedClock Clock, SessionOperator Op) NewIncident()
    {
        var clock = new FixedClock(T0);
        var op = new SessionOperator("Muster", "FFB 12/1");
        return (Incident.Start(clock, op), clock, op);
    }

    [Fact]
    public void A_placed_sign_keeps_its_key_name_place_and_time_and_is_recorded_in_the_etb()
    {
        var (incident, clock, op) = NewIncident();

        var sign = incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", Hauptstrasse);

        Assert.Same(sign, Assert.Single(incident.MapSigns));
        Assert.Equal(("gesperrt", "Gesperrt", Hauptstrasse), (sign.Key, sign.Name, sign.Position));
        Assert.Equal((T0, "Muster (FFB 12/1)"), (sign.PlacedAt, sign.PlacedBy));
        Assert.Equal((false, false, 0), (sign.IsSuspected, sign.IsAcute, sign.Rotation));
        Assert.Equal("Taktisches Zeichen „Gesperrt“ auf der Lagekarte eingetragen", incident.Journal[^1].Text);
        Assert.Equal(EtbDirection.System, incident.Journal[^1].Direction);
    }

    [Fact]
    public void The_same_sign_can_be_placed_more_than_once()
    {
        var (incident, clock, op) = NewIncident();

        var first = incident.AddMapSign(clock, op, "vollbrand", "Vollbrand", Hauptstrasse);
        var second = incident.AddMapSign(clock, op, "vollbrand", "Vollbrand", Hauptstrasse);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, incident.MapSigns.Count);
    }

    [Fact]
    public void Moving_a_sign_keeps_the_time_it_was_placed_and_writes_nothing_to_the_etb()
    {
        var (incident, clock, op) = NewIncident();
        var sign = incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", Hauptstrasse);
        var entries = incident.Journal.Count;

        var moved = incident.MoveMapSign(new FixedClock(T0.AddHours(2)), op, sign.Id, Festwiese);

        Assert.Equal((Festwiese, T0), (moved.Position, moved.PlacedAt));
        Assert.Same(moved, Assert.Single(incident.MapSigns));
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Fact]
    public void A_change_touches_only_what_it_names_and_writes_nothing_to_the_etb()
    {
        var (incident, clock, op) = NewIncident();
        var sign = incident.AddMapSign(clock, op, "einbahnstrasse", "Einbahnstraßenregelung", Hauptstrasse);
        var entries = incident.Journal.Count;

        incident.ChangeMapSign(clock, op, sign.Id, isSuspected: true);
        incident.ChangeMapSign(clock, op, sign.Id, turnBy: 45);
        var changed = incident.ChangeMapSign(clock, op, sign.Id, isAcute: true);

        Assert.Equal((true, true, 45), (changed.IsSuspected, changed.IsAcute, changed.Rotation));
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Theory]
    [InlineData(360, 0)]
    [InlineData(375, 15)]
    [InlineData(-15, 345)]
    [InlineData(int.MinValue, 232)]
    public void A_rotation_is_kept_within_one_turn(int given, int kept)
    {
        var (incident, clock, op) = NewIncident();
        var sign = incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", Hauptstrasse);

        Assert.Equal(kept, incident.ChangeMapSign(clock, op, sign.Id, turnBy: given).Rotation);
    }

    [Fact]
    public void A_removed_sign_is_gone_and_recorded_in_the_etb()
    {
        var (incident, clock, op) = NewIncident();
        var sign = incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", Hauptstrasse);

        incident.RemoveMapSign(clock, op, sign.Id);

        Assert.Empty(incident.MapSigns);
        Assert.Equal("Taktisches Zeichen „Gesperrt“ von der Lagekarte genommen", incident.Journal[^1].Text);
    }

    [Fact]
    public void A_sign_that_is_gone_cannot_be_moved_changed_or_removed()
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<KeyNotFoundException>(() => incident.MoveMapSign(clock, op, Guid.NewGuid(), Festwiese));
        Assert.Throws<KeyNotFoundException>(() => incident.ChangeMapSign(clock, op, Guid.NewGuid(), isAcute: true));
        Assert.Throws<KeyNotFoundException>(() => incident.RemoveMapSign(clock, op, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("", "Gesperrt")]
    [InlineData("  ", "Gesperrt")]
    [InlineData("gesperrt", " ")]
    public void A_sign_without_key_or_name_is_refused(string key, string name)
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<ArgumentException>(() => incident.AddMapSign(clock, op, key, name, Hauptstrasse));
        Assert.Empty(incident.MapSigns);
    }

    [Fact]
    public void An_oversized_key_or_name_from_a_peer_is_refused()
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<ArgumentException>(() => incident.AddMapSign(clock, op, new string('k', MapSign.MaxKeyLength + 1), "Gesperrt", Hauptstrasse));
        Assert.Throws<ArgumentException>(() => incident.AddMapSign(clock, op, "gesperrt", new string('n', MapSign.MaxNameLength + 1), Hauptstrasse));
        incident.AddMapSign(clock, op, new string('k', MapSign.MaxKeyLength), new string('n', MapSign.MaxNameLength), Hauptstrasse);

        Assert.Single(incident.MapSigns);
    }

    [Fact]
    public void An_Einsatz_takes_no_more_than_its_most_signs()
    {
        var (incident, clock, op) = NewIncident();
        for (var i = 0; i < Incident.MaxMapSigns; i++)
        {
            incident.AddMapSign(clock, op, "gefahr", "Gefahr", Hauptstrasse);
        }

        var refusal = Assert.Throws<InvalidOperationException>(() => incident.AddMapSign(clock, op, "gefahr", "Gefahr", Hauptstrasse));

        Assert.Equal("Ein Einsatz hat höchstens 500 taktische Zeichen auf der Lagekarte.", refusal.Message);
        Assert.Equal(Incident.MaxMapSigns, incident.MapSigns.Count);
    }

    [Fact]
    public void A_closed_Einsatz_keeps_its_signs_as_they_are()
    {
        var (incident, clock, op) = NewIncident();
        var sign = incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", Hauptstrasse);
        incident.Close(clock, op);

        Assert.Throws<IncidentClosedException>(() => incident.AddMapSign(clock, op, "gefahr", "Gefahr", Hauptstrasse));
        Assert.Throws<IncidentClosedException>(() => incident.MoveMapSign(clock, op, sign.Id, Festwiese));
        Assert.Throws<IncidentClosedException>(() => incident.ChangeMapSign(clock, op, sign.Id, isAcute: true));
        Assert.Throws<IncidentClosedException>(() => incident.RemoveMapSign(clock, op, sign.Id));
        Assert.Same(sign, Assert.Single(incident.MapSigns));
    }

    [Fact]
    public void A_damaged_record_reads_back_as_the_nearest_valid_sign()
    {
        var sign = MapSign.Rehydrate(Guid.NewGuid(), null, new string('n', 500), Hauptstrasse, T0, null, isSuspected: true, isAcute: false, rotation: -90);

        Assert.Equal("unbekannt", sign.Key);
        Assert.Equal(MapSign.MaxNameLength, sign.Name.Length);
        Assert.Equal((string.Empty, true, false, 270), (sign.PlacedBy, sign.IsSuspected, sign.IsAcute, sign.Rotation));
        Assert.Equal("Taktisches Zeichen", MapSign.Rehydrate(Guid.NewGuid(), "x", " ", Hauptstrasse, T0, null, false, false, 0).Name);
    }

    [Fact]
    public void Turns_add_up()
    {
        var sign = MapSign.Create("gesperrt", "Gesperrt", Hauptstrasse, T0, "Bauer").With(null, null, 350);

        Assert.Equal(20, sign.With(null, null, 30).Rotation);
        Assert.InRange(sign.With(null, null, int.MaxValue).Rotation, 0, 359);
        Assert.InRange(sign.With(null, null, int.MinValue).Rotation, 0, 359);
    }

    [Theory]
    [InlineData("bereitstellungsraum")]
    [InlineData(" Bereitstellungsraum ")]
    public void A_Bereitstellungsraum_is_never_placed_as_a_sign_of_its_own(string key)
    {
        Assert.Throws<ArgumentException>(() => MapSign.Create(key, "Bereitstellungsraum", Hauptstrasse, T0, "Bauer"));
    }
}
