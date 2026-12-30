using LageBuch.Domain.Etb;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Domain.Tests;

public class MapSketchTests
{
    private const string Flood = "ueberschwemmtes-gebiet-flaeche";
    private const string FloodName = "Überschwemmtes Gebiet";
    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));
    private static readonly GeoPoint[] Triangle = [new(48.1785, 11.2555), new(48.1763, 11.2588), new(48.1770, 11.2530)];
    private static readonly GeoPoint[] Line = Triangle[..2];

    private static (Incident Incident, FixedClock Clock, SessionOperator Op) NewIncident()
    {
        var clock = new FixedClock(T0);
        var op = new SessionOperator("Muster", "FFB 12/1");
        return (Incident.Start(clock, op), clock, op);
    }

    private static GeoPoint[] Points(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new GeoPoint(48 + (i * 0.0001), 11))];

    [Fact]
    public void A_drawn_area_is_kept_with_its_points_time_and_author()
    {
        var (incident, clock, op) = NewIncident();
        var given = Triangle.ToList();

        var sketch = incident.AddMapSketch(clock, op, $" {Flood} ", $" {FloodName} ", isArea: true, given);
        given.Clear();

        Assert.Same(sketch, Assert.Single(incident.MapSketches));
        Assert.Equal((Flood, FloodName, FloodName, true), (sketch.Key, sketch.Name, sketch.Title, sketch.IsArea));
        Assert.Equal(Triangle, sketch.Points);
        Assert.Equal((T0, "Muster (FFB 12/1)"), (sketch.DrawnAt, sketch.DrawnBy));
        Assert.Null(sketch.Label);
        Assert.Equal((false, false, false), (sketch.IsPlanned, sketch.IsReversed, sketch.HasArrows));
    }

    [Fact]
    public void Drawing_and_removing_write_an_etb_entry()
    {
        var (incident, clock, op) = NewIncident();

        var sketch = incident.AddMapSketch(clock, op, Flood, FloodName, true, Triangle);
        Assert.Equal("„Überschwemmtes Gebiet“ auf der Lagekarte eingezeichnet", incident.Journal[^1].Text);
        Assert.Equal(EtbDirection.System, incident.Journal[^1].Direction);

        incident.ChangeMapSketch(clock, op, sketch.Id, label: "Nord");
        incident.RemoveMapSketch(clock, op, sketch.Id);

        Assert.Empty(incident.MapSketches);
        Assert.Equal("„Überschwemmtes Gebiet (Nord)“ von der Lagekarte genommen", incident.Journal[^1].Text);
        Assert.Equal(EtbDirection.System, incident.Journal[^1].Direction);
    }

    [Fact]
    public void Changing_a_sketch_writes_no_etb_entry_and_keeps_the_time_it_was_drawn()
    {
        var (incident, clock, op) = NewIncident();
        var sketch = incident.AddMapSketch(clock, op, "rettungsweg", "Rettungsweg", false, Line);
        var entries = incident.Journal.Count;

        var changed = incident.ChangeMapSketch(
            new FixedClock(T0.AddHours(2)), op, sketch.Id, " Nord ", Triangle, isPlanned: true, isReversed: true, hasArrows: true);

        Assert.Same(changed, Assert.Single(incident.MapSketches));
        Assert.Equal((sketch.Id, "Nord", T0), (changed.Id, changed.Label, changed.DrawnAt));
        Assert.Equal(Triangle, changed.Points);
        Assert.Equal((true, true, true), (changed.IsPlanned, changed.IsReversed, changed.HasArrows));
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Fact]
    public void Null_leaves_a_value_and_an_empty_label_clears_it()
    {
        var (incident, clock, op) = NewIncident();
        var id = incident.AddMapSketch(clock, op, "rettungsweg", "Rettungsweg", false, Line).Id;
        incident.ChangeMapSketch(clock, op, id, "Nord", null, true, true, true);

        var kept = incident.ChangeMapSketch(clock, op, id);
        Assert.Equal(("Nord", true, true, true), (kept.Label, kept.IsPlanned, kept.IsReversed, kept.HasArrows));
        Assert.Equal(Line, kept.Points);

        var cleared = incident.ChangeMapSketch(clock, op, id, label: " ", isPlanned: false, isReversed: false, hasArrows: false);
        Assert.Null(cleared.Label);
        Assert.Equal((false, false, false), (cleared.IsPlanned, cleared.IsReversed, cleared.HasArrows));
    }

    [Fact]
    public void A_line_needs_two_points_and_an_area_three()
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, "a", "A", false, Points(1)));
        Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, "a", "A", true, Points(2)));
        Assert.Empty(incident.MapSketches);
        var line = incident.AddMapSketch(clock, op, "a", "A", false, Points(2));
        var area = incident.AddMapSketch(clock, op, "a", "A", true, Points(3));

        Assert.Throws<ArgumentException>(() => incident.ChangeMapSketch(clock, op, line.Id, points: Points(1)));
        Assert.Throws<ArgumentException>(() => incident.ChangeMapSketch(clock, op, area.Id, points: Points(2)));
        Assert.Equal([line, area], incident.MapSketches);
    }

    [Fact]
    public void More_than_200_points_are_refused()
    {
        var (incident, clock, op) = NewIncident();

        var refusal = Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, "a", "A", false, Points(201)));
        Assert.Contains("200", refusal.Message, StringComparison.Ordinal);
        var sketch = incident.AddMapSketch(clock, op, "a", "A", false, Points(200));
        Assert.Throws<ArgumentException>(() => incident.ChangeMapSketch(clock, op, sketch.Id, points: Points(201)));
        Assert.Equal(200, Assert.Single(incident.MapSketches).Points.Count);
    }

    [Fact]
    public void The_201st_sketch_is_refused()
    {
        var (incident, clock, op) = NewIncident();
        for (var i = 0; i < 200; i++)
        {
            incident.AddMapSketch(clock, op, "a", "A", false, Line);
        }

        var refusal = Assert.Throws<InvalidOperationException>(() => incident.AddMapSketch(clock, op, "a", "A", false, Line));

        Assert.Equal("Ein Einsatz hat höchstens 200 Linien und Flächen auf der Lagekarte.", refusal.Message);
        Assert.Equal(200, incident.MapSketches.Count);
    }

    [Theory]
    [InlineData("", "A")]
    [InlineData("a", " ")]
    public void A_sketch_without_key_or_name_is_refused(string key, string name)
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, key, name, false, Line));
    }

    [Fact]
    public void Too_long_a_label_key_or_name_is_refused()
    {
        var (incident, clock, op) = NewIncident();
        Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, new string('k', 65), "A", false, Line));
        Assert.Throws<ArgumentException>(() => incident.AddMapSketch(clock, op, "a", new string('n', 121), false, Line));
        var sketch = incident.AddMapSketch(clock, op, new string('k', 64), new string('n', 120), false, Line);

        Assert.Throws<ArgumentException>(() => incident.ChangeMapSketch(clock, op, sketch.Id, label: new string('l', 41)));
        Assert.Equal(40, incident.ChangeMapSketch(clock, op, sketch.Id, label: new string('l', 40)).Label?.Length);
    }

    [Fact]
    public void A_damaged_sketch_reads_back_as_the_nearest_valid_one_or_not_at_all()
    {
        static MapSketch Kept(MapSketch? read) => Assert.IsType<MapSketch>(read);
        static MapSketch? Read(int points, bool isArea, string? key = null, string? name = null, string? label = null) =>
            MapSketch.Rehydrate(Guid.NewGuid(), key, name, label, isArea, Points(points), T0, null, true, false, true);

        var sketch = Kept(Read(201, isArea: false, label: new string('l', 50)));
        Assert.Equal(("unbekannt", "Zeichnung", string.Empty), (sketch.Key, sketch.Name, sketch.DrawnBy));
        Assert.Equal((200, 40), (sketch.Points.Count, sketch.Label?.Length));
        Assert.Equal((true, false, true), (sketch.IsPlanned, sketch.IsReversed, sketch.HasArrows));
        Assert.Equal(("riegelstellung", "Riegelstellung"), (Kept(Read(2, false, "riegelstellung", "Riegelstellung")).Key, Kept(Read(2, false, name: "Riegelstellung")).Name));
        Assert.Equal(120, Kept(Read(2, false, name: new string('n', 500))).Name.Length);
        Assert.Null(Read(1, isArea: false));
        Assert.Null(Read(2, isArea: true));
        Assert.NotNull(Read(3, isArea: true));
    }

    [Fact]
    public void A_stored_sketch_keeps_its_author()
    {
        var sketch = MapSketch.Rehydrate(Guid.NewGuid(), "a", "A", null, false, Line, T0, "Muster (FFB 12/1)", false, false, false);

        Assert.Equal("Muster (FFB 12/1)", sketch?.DrawnBy);
    }

    [Fact]
    public void A_refusal_says_what_is_wrong()
    {
        var (incident, clock, op) = NewIncident();
        var sketch = incident.AddMapSketch(clock, op, "a", "A", false, Line);
        string Refused(Action act) => Assert.Throws<ArgumentException>(act).Message;

        Assert.StartsWith("Eine Linie braucht mindestens 2 Punkte.", Refused(() => incident.AddMapSketch(clock, op, "a", "A", false, Points(1))), StringComparison.Ordinal);
        Assert.StartsWith("Eine Fläche braucht mindestens 3 Punkte.", Refused(() => incident.AddMapSketch(clock, op, "a", "A", true, Points(2))), StringComparison.Ordinal);
        Assert.StartsWith("Die Bezeichnung hat höchstens 40 Zeichen.", Refused(() => incident.ChangeMapSketch(clock, op, sketch.Id, label: new string('l', 41))), StringComparison.Ordinal);
        Assert.StartsWith("Bezeichnung der Linie oder Fläche ist zu lang.", Refused(() => incident.AddMapSketch(clock, op, "a", new string('n', 121), false, Line)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_closed_incident_takes_no_sketch()
    {
        var (incident, clock, op) = NewIncident();
        var sketch = incident.AddMapSketch(clock, op, "a", "A", false, Line);
        incident.Close(clock, op);

        Assert.Throws<IncidentClosedException>(() => incident.AddMapSketch(clock, op, "a", "A", false, Line));
        Assert.Throws<IncidentClosedException>(() => incident.ChangeMapSketch(clock, op, sketch.Id, label: "Nord"));
        Assert.Throws<IncidentClosedException>(() => incident.RemoveMapSketch(clock, op, sketch.Id));
        Assert.Same(sketch, Assert.Single(incident.MapSketches));
    }

    [Fact]
    public void An_unknown_id_is_refused()
    {
        var (incident, clock, op) = NewIncident();

        Assert.Throws<KeyNotFoundException>(() => incident.ChangeMapSketch(clock, op, Guid.NewGuid(), isPlanned: true));
        Assert.Throws<KeyNotFoundException>(() => incident.RemoveMapSketch(clock, op, Guid.NewGuid()));
    }
}
