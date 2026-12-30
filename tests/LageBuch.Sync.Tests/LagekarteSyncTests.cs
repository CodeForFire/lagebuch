using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Sync.Tests;

public class LagekarteSyncTests
{
    private static readonly OperatorDto Peer = new("Bauer", "FFB 3");

    [Fact]
    public void The_Einsatzort_marked_on_a_client_reaches_the_host_and_is_attributed()
    {
        var (incident, clock) = NewIncident();

        ApplyOverWire(new SetIncidentLocationCommand(Peer, 48.1785, 11.2555), incident, clock);

        Assert.Equal(new GeoPoint(48.1785, 11.2555), incident.Location);
        Assert.Equal("Bauer (FFB 3)", incident.Journal[^1].EnteredBy);

        ApplyOverWire(new SetIncidentLocationCommand(Peer, null, null), incident, clock);
        Assert.Null(incident.Location);
    }

    [Fact]
    public void A_unit_placed_on_a_client_stands_there_on_the_host()
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 6, callSign: "LF 10/1");

        ApplyOverWire(new PlaceForceUnitCommand(Peer, unit.Id, 48.17633, 11.25881), incident, clock);
        Assert.Equal(new GeoPoint(48.17633, 11.25881), incident.Forces.Single().Position);

        ApplyOverWire(new PlaceForceUnitCommand(Peer, unit.Id, null, null), incident, clock);
        Assert.Null(incident.Forces.Single().Position);
    }

    // A peer's numbers are refused like any other bad command -- never read as "take it off".
    [Theory]
    [InlineData(48.1, null)]
    [InlineData(null, 11.2)]
    [InlineData(double.NaN, 11.2)]
    [InlineData(48.1, double.PositiveInfinity)]
    [InlineData(95.0, 11.2)]
    [InlineData(48.1, -999.0)]
    public void A_coordinate_that_is_no_position_is_refused_and_changes_nothing(double? lat, double? lon)
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 6);
        incident.SetLocation(clock, new SessionOperator("Host", "FFB 1"), new GeoPoint(48.1785, 11.2555));
        incident.PlaceForceUnit(clock, new SessionOperator("Host", "FFB 1"), unit.Id, new GeoPoint(48.1785, 11.2555));
        var entries = incident.Journal.Count;

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new SetIncidentLocationCommand(Peer, lat, lon), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new PlaceForceUnitCommand(Peer, unit.Id, lat, lon), incident, clock));

        Assert.Equal(new GeoPoint(48.1785, 11.2555), incident.Location);
        Assert.Equal(new GeoPoint(48.1785, 11.2555), incident.Forces.Single().Position);
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Fact]
    public void A_joining_client_sees_the_Einsatzort_and_every_position()
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        var placed = incident.AddForceUnit(clock, op, "Aich", 6);
        incident.AddForceUnit(clock, op, "Puch", 9);
        incident.SetLocation(clock, op, new GeoPoint(48.1785, 11.2555));
        incident.PlaceForceUnit(clock, op, placed.Id, new GeoPoint(48.17633, 11.25881));

        var json = SyncJson.Serialize(SnapshotMapper.ToSnapshot(incident));
        var copy = SnapshotMapper.FromSnapshot(SyncJson.Deserialize<IncidentSnapshot>(json));

        Assert.Equal(incident.Location, copy.Location);
        Assert.Equal(new GeoPoint(48.17633, 11.25881), copy.Forces.Single(u => u.Id == placed.Id).Position);
        Assert.Null(copy.Forces.Single(u => u.Id != placed.Id).Position);
    }

    [Fact]
    public void A_snapshot_from_a_hostile_host_with_impossible_coordinates_costs_the_marks_only()
    {
        var (incident, clock) = NewIncident();
        incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 6);
        var snapshot = SnapshotMapper.ToSnapshot(incident) with { LocationLatitude = double.NaN, LocationLongitude = 11.2 };
        snapshot = snapshot with { Forces = [snapshot.Forces[0] with { PositionLatitude = 400, PositionLongitude = 11.2 }] };

        var copy = SnapshotMapper.FromSnapshot(snapshot);

        Assert.Null(copy.Location);
        Assert.Null(copy.Forces.Single().Position);
    }

    [Fact]
    public void A_unit_recorded_on_a_client_with_a_vehicle_type_carries_it_on_the_host()
    {
        var (incident, clock) = NewIncident();

        ApplyOverWire(new AddForceUnitCommand(Peer, "Aich", 9, "Florian Aich 40/1", null, null, 0, VehicleType: "HLF"), incident, clock);

        Assert.Equal("HLF", incident.Forces.Single().VehicleType);
    }

    [Fact]
    public void A_vehicle_type_set_on_a_client_reaches_the_host_and_is_attributed()
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 9);

        ApplyOverWire(new SetForceUnitVehicleTypeCommand(Peer, unit.Id, "DLK"), incident, clock);

        Assert.Equal("DLK", incident.Forces.Single().VehicleType);
        Assert.Equal("Bauer (FFB 3)", incident.Journal[^1].EnteredBy);
    }

    [Fact]
    public void An_overlong_vehicle_type_from_a_peer_is_refused_and_changes_nothing()
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 9, vehicleType: "LF");
        var entries = incident.Journal.Count;
        var overlong = new string('X', VehicleTypes.MaxLength + 1);

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new SetForceUnitVehicleTypeCommand(Peer, unit.Id, overlong), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddForceUnitCommand(Peer, "Puch", 9, null, null, null, 0, VehicleType: overlong), incident, clock));

        Assert.Equal("LF", incident.Forces.Single().VehicleType);
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Fact]
    public void A_label_moved_on_a_client_stands_there_on_the_host()
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 9);

        ApplyOverWire(new MoveForceUnitLabelCommand(Peer, unit.Id, 30, -50), incident, clock);
        Assert.Equal(new LabelOffset(30, -50), incident.Forces.Single().LabelOffset);

        ApplyOverWire(new MoveForceUnitLabelCommand(Peer, unit.Id, null, null), incident, clock);
        Assert.Null(incident.Forces.Single().LabelOffset);
    }

    [Theory]
    [InlineData(30.0, null)]
    [InlineData(null, -50.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(0.0, double.NegativeInfinity)]
    [InlineData(1e9, 0.0)]
    public void A_label_offset_off_any_screen_is_refused_and_changes_nothing(double? dx, double? dy)
    {
        var (incident, clock) = NewIncident();
        var unit = incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 9);
        incident.MoveForceUnitLabel(clock, new SessionOperator("Host", "FFB 1"), unit.Id, new LabelOffset(10, 10));

        var refused = Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new MoveForceUnitLabelCommand(Peer, unit.Id, dx, dy), incident, clock));
        Assert.StartsWith("Ungültiger Versatz.", refused.Message, StringComparison.Ordinal);

        Assert.Equal(new LabelOffset(10, 10), incident.Forces.Single().LabelOffset);
    }

    [Fact]
    public void A_joining_client_sees_each_unit_s_vehicle_type_and_label_offset()
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        var unit = incident.AddForceUnit(clock, op, "Aich", 9, vehicleType: "HLF");
        incident.MoveForceUnitLabel(clock, op, unit.Id, new LabelOffset(30, -50));

        var json = SyncJson.Serialize(SnapshotMapper.ToSnapshot(incident));
        var copy = SnapshotMapper.FromSnapshot(SyncJson.Deserialize<IncidentSnapshot>(json)).Forces.Single();

        Assert.Equal("HLF", copy.VehicleType);
        Assert.Equal(new LabelOffset(30, -50), copy.LabelOffset);
    }

    [Fact]
    public void A_snapshot_from_a_hostile_host_with_bad_sign_details_costs_only_those()
    {
        var (incident, clock) = NewIncident();
        incident.AddForceUnit(clock, new SessionOperator("Host", "FFB 1"), "Aich", 9);
        var snapshot = SnapshotMapper.ToSnapshot(incident);
        snapshot = snapshot with { Forces = [snapshot.Forces[0] with { VehicleType = new string('X', 500), LabelDx = double.NaN, LabelDy = 4 }] };

        var copy = SnapshotMapper.FromSnapshot(snapshot).Forces.Single();

        Assert.Null(copy.VehicleType);
        Assert.Null(copy.LabelOffset);
        Assert.Equal("Aich", copy.Brigade);
    }

    [Fact]
    public void A_Bereitstellungsraum_placed_on_a_client_stands_there_on_the_host_and_is_attributed()
    {
        var (incident, clock) = NewIncident();
        var node = incident.AddCommandNode(clock, new SessionOperator("Host", "FFB 1"), CommandNodeKind.Bereitstellung, "BR Nord");

        ApplyOverWire(new PlaceCommandNodeCommand(Peer, node.Id, 48.1801, 11.2533), incident, clock);
        Assert.Equal(new GeoPoint(48.1801, 11.2533), incident.FindCommandNode(node.Id)?.Position);
        Assert.Equal("Bauer (FFB 3)", incident.Journal[^1].EnteredBy);

        ApplyOverWire(new MoveCommandNodeLabelCommand(Peer, node.Id, -30, 24.5), incident, clock);
        Assert.Equal(new LabelOffset(-30, 24.5), incident.FindCommandNode(node.Id)?.LabelOffset);

        ApplyOverWire(new PlaceCommandNodeCommand(Peer, node.Id, null, null), incident, clock);
        Assert.Null(incident.FindCommandNode(node.Id)?.Position);
    }

    [Theory]
    [InlineData(48.1, null)]
    [InlineData(double.NaN, 11.2)]
    [InlineData(95.0, 11.2)]
    public void A_Bereitstellungsraum_coordinate_that_is_no_position_is_refused_and_changes_nothing(double? lat, double? lon)
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        var node = incident.AddCommandNode(clock, op, CommandNodeKind.Bereitstellung, "BR Nord");
        incident.PlaceCommandNode(clock, op, node.Id, new GeoPoint(48.1785, 11.2555));
        incident.MoveCommandNodeLabel(clock, op, node.Id, new LabelOffset(10, 10));
        var entries = incident.Journal.Count;

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new PlaceCommandNodeCommand(Peer, node.Id, lat, lon), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new MoveCommandNodeLabelCommand(Peer, node.Id, lat, 1e9), incident, clock));

        Assert.Equal(new GeoPoint(48.1785, 11.2555), incident.FindCommandNode(node.Id)?.Position);
        Assert.Equal(new LabelOffset(10, 10), incident.FindCommandNode(node.Id)?.LabelOffset);
        Assert.Equal(entries, incident.Journal.Count);
    }

    [Fact]
    public void A_peer_cannot_put_an_Abschnitt_on_the_map()
    {
        var (incident, clock) = NewIncident();
        var node = incident.AddCommandNode(clock, new SessionOperator("Host", "FFB 1"), CommandNodeKind.Abschnitt, "Nord");

        Assert.Throws<InvalidOperationException>(() => CommandApplier.Apply(new PlaceCommandNodeCommand(Peer, node.Id, 48.1801, 11.2533), incident, clock));

        Assert.Null(incident.FindCommandNode(node.Id)?.Position);
    }

    [Fact]
    public void A_joining_client_sees_each_Bereitstellungsraum_on_the_map()
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        var node = incident.AddCommandNode(clock, op, CommandNodeKind.Bereitstellung, "BR Nord");
        incident.AddCommandNode(clock, op, CommandNodeKind.Bereitstellung, "BR Süd");
        incident.PlaceCommandNode(clock, op, node.Id, new GeoPoint(48.1801, 11.2533));
        incident.MoveCommandNodeLabel(clock, op, node.Id, new LabelOffset(-30, 24.5));

        var json = SyncJson.Serialize(SnapshotMapper.ToSnapshot(incident));
        var copy = SnapshotMapper.FromSnapshot(SyncJson.Deserialize<IncidentSnapshot>(json));

        var placed = copy.CommandNodes.Single(n => n.Id == node.Id);
        Assert.Equal(new GeoPoint(48.1801, 11.2533), placed.Position);
        Assert.Equal(new LabelOffset(-30, 24.5), placed.LabelOffset);
        Assert.Null(copy.CommandNodes.Single(n => n.Id != node.Id).Position);
    }

    [Fact]
    public void A_snapshot_from_a_hostile_host_with_a_bad_Bereitstellungsraum_place_costs_only_the_mark()
    {
        var (incident, clock) = NewIncident();
        incident.AddCommandNode(clock, new SessionOperator("Host", "FFB 1"), CommandNodeKind.Bereitstellung, "BR Nord");
        var snapshot = SnapshotMapper.ToSnapshot(incident);
        Assert.NotNull(snapshot.CommandNodes);
        var dto = snapshot.CommandNodes[0] with { PositionLatitude = 95, PositionLongitude = 11.2, LabelDx = double.NaN, LabelDy = 4 };
        snapshot = snapshot with { CommandNodes = [dto] };

        var copy = SnapshotMapper.FromSnapshot(snapshot).CommandNodes.Single();

        Assert.Null(copy.Position);
        Assert.Null(copy.LabelOffset);
        Assert.Equal("BR Nord", copy.Name);
    }

    [Fact]
    public void A_sign_placed_moved_changed_and_removed_on_a_client_follows_on_the_host()
    {
        var (incident, clock) = NewIncident();

        ApplyOverWire(new AddMapSignCommand(Peer, "gesperrt", "Gesperrt", 48.1785, 11.2555), incident, clock);
        var sign = Assert.Single(incident.MapSigns);
        Assert.Equal(("gesperrt", "Gesperrt", "Bauer (FFB 3)", clock.Now), (sign.Key, sign.Name, sign.PlacedBy, sign.PlacedAt));

        ApplyOverWire(new MoveMapSignCommand(Peer, sign.Id, 48.17633, 11.25881), incident, clock);
        ApplyOverWire(new ChangeMapSignCommand(Peer, sign.Id, IsSuspected: true), incident, clock);
        ApplyOverWire(new ChangeMapSignCommand(Peer, sign.Id, TurnBy: 15), incident, clock);
        ApplyOverWire(new ChangeMapSignCommand(Peer, sign.Id, TurnBy: 15), incident, clock);
        var changed = Assert.Single(incident.MapSigns);
        Assert.Equal(
            (new GeoPoint(48.17633, 11.25881), true, false, 30),
            (changed.Position, changed.IsSuspected, changed.IsAcute, changed.Rotation));

        ApplyOverWire(new RemoveMapSignCommand(Peer, sign.Id), incident, clock);
        Assert.Empty(incident.MapSigns);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(48.1, null)]
    [InlineData(95.0, 11.2)]
    [InlineData(48.1, double.NaN)]
    public void A_sign_without_a_place_on_the_globe_is_refused(double? lat, double? lon)
    {
        var (incident, clock) = NewIncident();
        var sign = incident.AddMapSign(clock, new SessionOperator("Host", "FFB 1"), "gesperrt", "Gesperrt", new GeoPoint(48.1785, 11.2555));

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddMapSignCommand(Peer, "gefahr", "Gefahr", lat, lon), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new MoveMapSignCommand(Peer, sign.Id, lat, lon), incident, clock));

        Assert.Same(sign, Assert.Single(incident.MapSigns));
    }

    [Fact]
    public void A_joining_client_sees_every_sign_as_the_host_has_it()
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        var sign = incident.AddMapSign(clock, op, "einbahnstrasse", "Einbahnstraßenregelung", new GeoPoint(48.1785, 11.2555));
        incident.ChangeMapSign(clock, op, sign.Id, isSuspected: true, isAcute: true, turnBy: 45);
        incident.AddMapSign(clock, op, "neues-zeichen", "Neues Zeichen", new GeoPoint(48.17633, 11.25881));

        var json = SyncJson.Serialize(SnapshotMapper.ToSnapshot(incident));
        var copy = SnapshotMapper.FromSnapshot(SyncJson.Deserialize<IncidentSnapshot>(json));

        Assert.Equal(incident.MapSigns, copy.MapSigns);
    }

    [Fact]
    public void A_snapshot_from_a_hostile_host_with_a_sign_off_the_globe_costs_only_that_sign()
    {
        var (incident, clock) = NewIncident();
        var op = new SessionOperator("Host", "FFB 1");
        incident.AddMapSign(clock, op, "gesperrt", "Gesperrt", new GeoPoint(48.1785, 11.2555));
        var snapshot = SnapshotMapper.ToSnapshot(incident);
        Assert.NotNull(snapshot.MapSigns);
        var good = snapshot.MapSigns[0];
        snapshot = snapshot with { MapSigns = [good, good with { Id = Guid.NewGuid(), Latitude = 95 }, good] };

        Assert.Equal(incident.MapSigns, SnapshotMapper.FromSnapshot(snapshot).MapSigns);
    }

    [Fact]
    public void A_joined_device_draws_changes_and_removes_a_sketch()
    {
        var (incident, clock) = NewIncident();
        GeoPointDto[] line = [new(48.1801, 11.2533), new(48.1785, 11.2555)];
        GeoPointDto[] longer = [.. line, new(48.1770, 11.2530)];

        ApplyOverWire(new AddMapSketchCommand(Peer, "rettungsweg", "Rettungsweg", false, line), incident, clock);
        var drawn = Assert.Single(incident.MapSketches);
        Assert.Equal(("rettungsweg", "Rettungsweg", false, "Bauer (FFB 3)"), (drawn.Key, drawn.Name, drawn.IsArea, drawn.DrawnBy));
        Assert.Equal([new GeoPoint(48.1801, 11.2533), new GeoPoint(48.1785, 11.2555)], drawn.Points);

        ApplyOverWire(new ChangeMapSketchCommand(Peer, drawn.Id, "Nord", longer, IsPlanned: true, IsReversed: true, HasArrows: true), incident, clock);
        ApplyOverWire(new AddMapSketchCommand(Peer, "gefahrenbereich", "Gefahrenbereich", true, longer), incident, clock);
        var copy = SnapshotMapper.FromSnapshot(SyncJson.Deserialize<IncidentSnapshot>(SyncJson.Serialize(SnapshotMapper.ToSnapshot(incident))));

        Assert.Equal(["rettungsweg", "gefahrenbereich"], copy.MapSketches.Select(s => s.Key));
        var seen = copy.MapSketches[0];
        Assert.Equal((drawn.Id, "Rettungsweg", "Nord", false), (seen.Id, seen.Name, seen.Label, seen.IsArea));
        Assert.Equal((drawn.DrawnAt, drawn.DrawnBy), (seen.DrawnAt, seen.DrawnBy));
        Assert.Equal((true, true, true), (seen.IsPlanned, seen.IsReversed, seen.HasArrows));
        Assert.Equal(3, seen.Points.Count);
        Assert.Equal(new GeoPoint(48.1770, 11.2530), seen.Points[2]);
        Assert.True(copy.MapSketches[1].IsArea);
        Assert.False(copy.MapSketches[1].IsPlanned);

        ApplyOverWire(new ChangeMapSketchCommand(Peer, drawn.Id, IsReversed: false), incident, clock);
        var changed = incident.MapSketches[0];
        Assert.Equal(("Nord", 3, true, false, true), (changed.Label, changed.Points.Count, changed.IsPlanned, changed.IsReversed, changed.HasArrows));

        ApplyOverWire(new RemoveMapSketchCommand(Peer, drawn.Id), incident, clock);
        Assert.Equal("gefahrenbereich", Assert.Single(incident.MapSketches).Key);
    }

    [Theory]
    [InlineData(null, 11.2)]
    [InlineData(48.1, null)]
    [InlineData(999.0, 11.2)]
    [InlineData(48.1, double.NaN)]
    public void The_host_refuses_a_sketch_with_a_bad_point(double? lat, double? lon)
    {
        var (incident, clock) = NewIncident();
        GeoPointDto[] good = [new(48.1801, 11.2533), new(48.1785, 11.2555)];
        ApplyOverWire(new AddMapSketchCommand(Peer, "a", "A", false, good), incident, clock);
        var id = incident.MapSketches[0].Id;
        GeoPointDto[] bad = [.. good, new(lat, lon)];

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddMapSketchCommand(Peer, "a", "A", false, bad), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new ChangeMapSketchCommand(Peer, id, Points: bad), incident, clock));

        Assert.Equal(2, Assert.Single(incident.MapSketches).Points.Count);
    }

    [Fact]
    public void The_host_refuses_a_sketch_with_too_many_missing_or_null_points()
    {
        var (incident, clock) = NewIncident();
        var tooMany = Enumerable.Repeat(new GeoPointDto(48.1, 11.2), 201).ToList();

        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddMapSketchCommand(Peer, "a", "A", false, tooMany), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddMapSketchCommand(Peer, "a", "A", false, null), incident, clock));
        Assert.Throws<ArgumentException>(() => CommandApplier.Apply(new AddMapSketchCommand(Peer, "a", "A", false, [null, null]), incident, clock));

        Assert.Empty(incident.MapSketches);
    }

    [Fact]
    public void A_snapshot_with_a_damaged_sketch_keeps_the_others()
    {
        var (incident, clock) = NewIncident();
        GeoPointDto[] line = [new(48.1801, 11.2533), new(48.1785, 11.2555)];
        ApplyOverWire(new AddMapSketchCommand(Peer, "a", "A", false, line), incident, clock);
        var snapshot = SnapshotMapper.ToSnapshot(incident);
        Assert.NotNull(snapshot.MapSketches);
        var good = snapshot.MapSketches[0];

        var copy = SnapshotMapper.FromSnapshot(snapshot with
        {
            MapSketches =
            [
                null!,
                good with { Id = Guid.NewGuid(), Points = null },
                good with { Id = Guid.NewGuid(), Points = [new(400, 11), null, new(48, 11)] },
                good,
            ],
        });

        Assert.Equal(good.Id, Assert.Single(copy.MapSketches).Id);
        Assert.Empty(SnapshotMapper.FromSnapshot(snapshot with { MapSketches = null }).MapSketches);
    }

    private static (Incident Incident, FixedClock Clock) NewIncident()
    {
        var clock = new FixedClock();
        return (Incident.Start(clock, new SessionOperator("Host", "FFB 1"), keyword: null, incidentNumber: null), clock);
    }

    private static void ApplyOverWire(SyncCommand command, Incident incident, IClock clock) =>
        CommandApplier.Apply(SyncJson.Deserialize<SyncCommand>(SyncJson.Serialize(command)), incident, clock);
}
