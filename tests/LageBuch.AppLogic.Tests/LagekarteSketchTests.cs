using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using LageBuch.AppLogic.Services.Map;
using LageBuch.AppLogic.Services.Map.Sketches;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Map;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.Map;
using LageBuch.Sync;

namespace LageBuch.AppLogic.Tests;

/// <summary>Drawing lines and areas on the Lagekarte (#1102).</summary>
public sealed class LagekarteSketchTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));
    private static readonly GeoPoint A = new(48.1785, 11.2555);
    private static readonly GeoPoint B = new(48.17633, 11.25881);
    private static readonly GeoPoint C = new(48.1770, 11.2530);
    private static readonly GeoPoint D = new(48.1792, 11.2571);
    private static readonly GeoPoint E = new(48.1760, 11.2549);

    private readonly List<LagekarteViewModel> _opened = new();

    public void Dispose()
    {
        foreach (var vm in _opened)
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void Tapping_points_and_finishing_draws_the_area()
    {
        var (session, vm) = Open();

        Draw(vm, "gefahrenbereich", A, B, C);
        Assert.Empty(session.Incident.MapSketches);
        vm.FinishSketchCommand.Execute(null);

        var sketch = Assert.Single(session.Incident.MapSketches);
        Assert.Equal(("gefahrenbereich", "Gefahrenbereich", true), (sketch.Key, sketch.Name, sketch.IsArea));
        Assert.Equal([A, B, C], sketch.Points);
        Assert.False(vm.IsDrawing);
        Assert.Null(vm.DrawingHint);
        Assert.Equal("Gefahrenbereich", vm.SelectedSketch?.Name);
    }

    [Fact]
    public void The_hint_counts_the_points_and_says_what_the_kind_means()
    {
        var (_, vm) = Open();
        Assert.False(vm.IsDrawing);

        Draw(vm, "riegelstellung");
        Assert.True(vm.IsDrawing);
        Assert.Equal(("Riegelstellung: Punkte antippen", "Die Striche zeigen zur Gefahr"), (vm.DrawingHint, vm.DrawingDetail));
        vm.MapTappedCommand.Execute(A);
        Assert.Equal("Riegelstellung: Punkte antippen (1)", vm.DrawingHint);
    }

    [Theory]
    [InlineData("riegelstellung", 2)]
    [InlineData("gefahrenbereich", 3)]
    public void Finish_waits_for_two_points_of_a_line_and_three_of_an_area(string key, int needed)
    {
        var (session, vm) = Open();
        Assert.False(vm.FinishSketchCommand.CanExecute(null));
        Draw(vm, key);
        foreach (var point in new[] { A, B, C }.Take(needed))
        {
            Assert.False(vm.FinishSketchCommand.CanExecute(null));
            vm.MapTappedCommand.Execute(point);
        }

        Assert.True(vm.FinishSketchCommand.CanExecute(null));
        vm.FinishSketchCommand.Execute(null);
        Assert.Equal(needed, Assert.Single(session.Incident.MapSketches).Points.Count);
    }

    [Fact]
    public void Undo_takes_back_the_last_point_and_cancel_everything()
    {
        var (session, vm) = Open();
        Draw(vm, "gefahrenbereich", A, B);

        vm.UndoSketchPointCommand.Execute(null);
        Assert.Equal([A], vm.Draft?.Points);
        vm.UndoSketchPointCommand.Execute(null);
        Assert.False(vm.UndoSketchPointCommand.CanExecute(null));
        Assert.True(vm.IsDrawing);

        vm.MapTappedCommand.Execute(A);
        vm.CancelDrawingCommand.Execute(null);
        Assert.False(vm.IsDrawing);
        Assert.Empty(session.Incident.MapSketches);
        Assert.Empty(vm.MapShapes);
    }

    [Fact]
    public void The_201st_point_is_not_taken()
    {
        var (_, vm) = Open();
        Draw(vm, "riegelstellung", [.. Enumerable.Range(0, 200).Select(i => new GeoPoint(48 + (i * 0.001), 11))]);
        Assert.Equal("Riegelstellung: höchstens 200 Punkte", vm.DrawingHint);

        vm.MapTappedCommand.Execute(new GeoPoint(49, 11));

        Assert.Equal(200, vm.Draft?.Points.Count);
    }

    [Fact]
    public void A_second_tap_on_the_same_spot_adds_nothing()
    {
        var (_, vm) = Open();

        Draw(vm, "riegelstellung", A, A, B, A);

        Assert.Equal([A, B, A], vm.Draft?.Points);
    }

    [Fact]
    public void A_point_can_be_set_in_the_middle_of_the_map()
    {
        var (_, vm) = Open();
        vm.AddSketchPointAtCenterCommand.Execute(null);
        Assert.Null(vm.Draft);
        Draw(vm, "riegelstellung");
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(B, 17));

        vm.AddSketchPointAtCenterCommand.Execute(null);

        Assert.Equal(vm.Map.Center, Assert.Single(Assert.IsType<SketchDraft>(vm.Draft).Points));
    }

    [Fact]
    public void A_tap_on_a_sign_or_a_unit_while_drawing_adds_a_point_there()
    {
        var (session, vm) = Open();
        PlaceSignAndUnit(session);
        Draw(vm, "riegelstellung");

        vm.BeginMarkerDrag(vm.PlacedSigns[0], (100, 100), (100, 100));
        vm.EndMarkerDrag((101, 100), (_, _) => B);
        vm.BeginSignDrag(vm.Signs[0], (100, 100), new LabelOffset(10, 10));
        vm.EndSignDrag((101, 100), (_, _) => C);

        Assert.Equal([B, C], vm.Draft?.Points);
        Assert.Null(vm.SelectedSign);
    }

    [Fact]
    public void Dragging_a_sign_or_a_unit_while_drawing_moves_nothing_and_adds_no_point()
    {
        var (session, vm) = Open();
        PlaceSignAndUnit(session);
        Draw(vm, "riegelstellung");

        vm.BeginMarkerDrag(vm.PlacedSigns[0], (100, 100), (100, 100));
        Assert.False(vm.ContinueMarkerDrag((150, 100), (_, _) => B));
        vm.EndMarkerDrag((150, 100), (_, _) => B);
        vm.BeginSignDrag(vm.Signs[0], (100, 100), new LabelOffset(10, 10));
        Assert.False(vm.UpdateSignDrag((150, 100)));
        vm.EndSignDrag((150, 100), (_, _) => B);

        Assert.Empty(Assert.IsType<SketchDraft>(vm.Draft).Points);
        Assert.Equal(A, session.Incident.MapSigns[0].Position);
        Assert.Null(session.Incident.Forces[0].LabelOffset);
    }

    [Fact]
    public void A_change_from_another_device_leaves_the_drawing_alone()
    {
        var (session, vm) = Open();
        Draw(vm, "gefahrenbereich", A, B);

        session.AddMapSign("gefahr", "Gefahr", C);
        vm.ChangeRefused();

        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void A_refused_drawing_can_be_finished_again()
    {
        var (session, vm) = Open();
        for (var i = 0; i < Incident.MaxMapSketches; i++)
        {
            session.AddMapSketch("a", "A", false, [A, B]);
        }

        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        Assert.Equal("Nicht möglich: Ein Einsatz hat höchstens 200 Linien und Flächen auf der Lagekarte.", vm.ActionError);
        Assert.Equal([A, B], vm.Draft?.Points);

        session.RemoveMapSketch(session.Incident.MapSketches[0].Id);
        vm.FinishSketchCommand.Execute(null);
        Assert.Null(vm.ActionError);
        Assert.False(vm.IsDrawing);
        Assert.Equal("riegelstellung", session.Incident.MapSketches[^1].Key);
    }

    [Fact]
    public void A_drawing_sent_to_the_host_stays_on_the_map_until_it_arrives()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);

        vm.FinishSketchCommand.Execute(null);
        Assert.False(vm.IsDrawing);
        Assert.Equal([A, B], Assert.Single(vm.MapShapes).Parts[0]);

        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        Assert.Single(vm.MapShapes);

        // It has arrived, so a refusal now means something else.
        vm.ChangeRefused();
        Assert.False(vm.IsDrawing);
        local.RemoveMapSketch(local.Incident.MapSketches[0].Id);
        Assert.Empty(vm.MapShapes);
    }

    [Fact]
    public void A_drawing_the_host_never_got_comes_back_to_be_finished_again()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "gefahrenbereich", A, B, C);
        vm.FinishSketchCommand.Execute(null);

        vm.ChangeRefused();

        Assert.Equal([A, B, C], vm.Draft?.Points);
        Assert.True(vm.FinishSketchCommand.CanExecute(null));

        // The answer was only late: nothing is left to finish.
        local.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        Assert.False(vm.IsDrawing);
        Assert.Single(vm.MapShapes);
    }

    [Fact]
    public void A_refused_drawing_waits_until_the_next_one_is_done()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        Draw(vm, "gefahrenbereich", C);
        vm.ChangeRefused();
        Assert.Equal([C], vm.Draft?.Points);
        Assert.Equal([A, B], vm.MapShapes[0].Parts[0]);

        vm.CancelDrawingCommand.Execute(null);
        Assert.Equal([A, B], vm.Draft?.Points);

        vm.CancelDrawingCommand.Execute(null);
        Assert.False(vm.IsDrawing);
        Assert.Empty(vm.MapShapes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refused_drawing_waits_until_a_picked_sign_is_placed_or_put_back(bool place)
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.PlaceSignCommand.Execute(vm.Favourites.Single(f => f.Definition.Key == "gesperrt"));
        vm.ChangeRefused();
        Assert.True(vm.IsPlacing);
        Assert.False(vm.IsDrawing);

        if (place)
        {
            vm.MapTappedCommand.Execute(C);
        }
        else
        {
            vm.CancelPlacingCommand.Execute(null);
        }

        Assert.False(vm.IsPlacing);
        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void Two_refused_drawings_come_back_one_after_the_other()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        Draw(vm, "gefahrenbereich", A, B, C);
        vm.FinishSketchCommand.Execute(null);

        vm.ChangeRefused();
        Assert.Equal([A, B], vm.Draft?.Points);
        vm.FinishSketchCommand.Execute(null);
        Assert.Equal([A, B, C], vm.Draft?.Points);

        // The first arrives at the second try, and the one still waiting to be finished stays.
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        Assert.Equal([A, B, C], vm.Draft?.Points);
    }

    [Fact]
    public void A_refused_drawing_that_arrives_late_is_not_offered_again()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        Draw(vm, "gefahrenbereich", C);
        vm.ChangeRefused();

        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.CancelDrawingCommand.Execute(null);

        Assert.False(vm.IsDrawing);
        Assert.Single(vm.MapShapes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_drawing_that_came_back_is_not_lost_to_a_picked_sign_or_another_drawing(bool drawsAnother)
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.ChangeRefused();
        vm.MapTappedCommand.Execute(C);

        if (drawsAnother)
        {
            Draw(vm, "gefahrenbereich", A);
            Assert.Equal([A], vm.Draft?.Points);
            vm.CancelDrawingCommand.Execute(null);
        }
        else
        {
            vm.PlaceSignCommand.Execute(vm.Favourites.Single(f => f.Definition.Key == "gesperrt"));
            Assert.False(vm.IsDrawing);
            vm.MapTappedCommand.Execute(C);
        }

        Assert.Equal(("riegelstellung", 3), (vm.Draft?.Definition.Key, vm.Draft?.Points.Count));

        // Only the Lagebuchführer gives it up.
        vm.CancelPlacingCommand.Execute(null);
        Assert.False(vm.IsDrawing);
        Assert.Empty(vm.MapShapes);
    }

    [Fact]
    public void A_drawing_that_came_back_and_has_no_point_left_is_not_kept()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.ChangeRefused();
        vm.UndoSketchPointCommand.Execute(null);
        vm.UndoSketchPointCommand.Execute(null);

        Draw(vm, "gefahrenbereich");

        Assert.Empty(vm.MapShapes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_drawing_that_came_back_is_not_lost_to_a_new_Bereitstellungsraum(bool isRefused)
    {
        var (local, _) = Open();
        Action<string?>? created = null;
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { }, createBereitstellung: done => created = done);
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.CreateBereitstellungCommand.Execute(null);

        // Refused while the Organisation's dialog is open.
        vm.ChangeRefused();
        created?.Invoke("Nord");
        if (isRefused)
        {
            vm.ChangeRefused();
        }
        else
        {
            local.AddCommandNode(CommandNodeKind.Bereitstellung, "Nord");
            Assert.True(vm.IsPlacing);
            vm.MapTappedCommand.Execute(C);
        }

        Assert.False(vm.IsPlacing);
        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void A_drawing_that_came_back_can_be_finished_when_no_Bereitstellungsraum_can_be_set_up()
    {
        var (local, _) = Open();
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.ChangeRefused();

        vm.CreateBereitstellungCommand.Execute(null);

        Assert.NotNull(vm.ActionError);
        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void An_equal_sketch_drawn_before_is_not_the_answer_to_a_new_one()
    {
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        using var vm = new LagekarteViewModel(HeldSession.Over(local), () => { });
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);

        vm.ChangeRefused();

        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void Choosing_an_address_marks_the_Einsatzort_and_keeps_the_drawing()
    {
        var (session, vm) = Open();
        Draw(vm, "rettungsweg", A, B);

        vm.ChooseAddressCommand.Execute(new LagekarteAddressRow(new AddressHit("Hauptstraße", "12", "82256", "Musterstadt", string.Empty, C), null));

        Assert.Equal(C, session.Incident.Location);
        Assert.Equal([A, B], vm.Draft?.Points);
    }

    [Fact]
    public void Picking_a_sign_cancels_the_drawing_and_drawing_cancels_the_pick()
    {
        var (_, vm) = Open();
        Draw(vm, "riegelstellung", A);

        vm.PlaceSignCommand.Execute(vm.Favourites.Single(f => f.Definition.Key == "gesperrt"));
        Assert.True(vm.IsPlacing);
        Assert.False(vm.IsDrawing);

        Draw(vm, "riegelstellung");
        Assert.False(vm.IsPlacing);
        Assert.Empty(Assert.IsType<SketchDraft>(vm.Draft).Points);
    }

    [Fact]
    public void Escape_cancels_the_drawing()
    {
        var (_, vm) = Open();
        Draw(vm, "riegelstellung", A);

        // The view's Escape key runs this command.
        vm.CancelPlacingCommand.Execute(null);

        Assert.False(vm.IsDrawing);
    }

    [Fact]
    public void Tapping_a_sketch_opens_its_card_and_a_tap_elsewhere_closes_it()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);

        vm.MapTappedCommand.Execute(A);
        Assert.Equal("Riegelstellung", vm.SelectedSketch?.Name);
        Assert.True(vm.HasSelectedSketch);
        Assert.Equal("Die Striche zeigen zur Gefahr · gezeichnet 30.12. 14:32", vm.SelectedSketch?.Detail);

        vm.MapTappedCommand.Execute(new GeoPoint(48.2, 11.3));
        Assert.False(vm.HasSelectedSketch);

        vm.MapTappedCommand.Execute(A);
        vm.CloseSketchCommand.Execute(null);
        Assert.Null(vm.SelectedSketch);
    }

    [Fact]
    public void A_water_point_on_a_sketch_wins_and_the_cards_exclude_each_other()
    {
        var (session, vm) = Open();
        session.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        session.AddMapSign("gesperrt", "Gesperrt", A);
        var hydrant = new WaterPoint(B, WaterPointKind.Hydrant, "UH 100");
        vm.WaterPoints = [hydrant];
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(B, 17));

        vm.MapTappedCommand.Execute(A);
        Assert.NotNull(vm.SelectedSketch);
        vm.MapTappedCommand.Execute(B);
        Assert.Equal(hydrant, vm.SelectedWaterPoint);
        Assert.Null(vm.SelectedSketch);

        vm.MapTappedCommand.Execute(A);
        Assert.Null(vm.SelectedWaterPoint);
        vm.BeginMarkerDrag(vm.PlacedSigns[0], (100, 100), (100, 100));
        vm.EndMarkerDrag((101, 100), (_, _) => A);
        Assert.NotNull(vm.SelectedSign);
        Assert.Null(vm.SelectedSketch);
        vm.MapTappedCommand.Execute(A);
        Assert.Null(vm.SelectedSign);
        Assert.NotNull(vm.SelectedSketch);
    }

    [Fact]
    public void Starting_to_draw_or_to_place_closes_the_card()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        session.AddMapSign("gesperrt", "Gesperrt", C);

        vm.MapTappedCommand.Execute(A);
        Draw(vm, "riegelstellung");
        Assert.Null(vm.SelectedSketch);
        vm.CancelDrawingCommand.Execute(null);

        vm.SelectedWaterPoint = new WaterPoint(B, WaterPointKind.Hydrant, "UH 100");
        Draw(vm, "riegelstellung");
        Assert.Null(vm.SelectedWaterPoint);
        vm.CancelDrawingCommand.Execute(null);

        vm.MapTappedCommand.Execute(A);
        vm.PlaceSignCommand.Execute(vm.Favourites.Single(f => f.Definition.Key == "gesperrt"));
        Assert.Null(vm.SelectedSketch);
    }

    [Fact]
    public void Another_device_removing_the_sketch_closes_its_card()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.SketchLabel = "Nord";

        session.RemoveMapSketch(session.Incident.MapSketches[0].Id);

        Assert.Null(vm.SelectedSketch);
        Assert.Null(vm.ActionError);
        Assert.Equal(string.Empty, vm.SketchLabel);
    }

    [Fact]
    public void Renaming_and_removing_go_through_the_session()
    {
        var (session, vm) = Open();
        session.AddMapSketch("grenze-einsatzabschnitt", "Grenze eines Einsatzabschnittes", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        Assert.Equal(string.Empty, vm.SketchLabel);

        vm.SketchLabel = " Nord ";
        vm.RenameSketchCommand.Execute(null);
        Assert.Equal("Nord", session.Incident.MapSketches[0].Label);
        Assert.Equal(("Nord", "Nord"), (vm.SelectedSketch?.Label, vm.SketchLabel));

        vm.SketchLabel = string.Empty;
        vm.RenameSketchCommand.Execute(null);
        Assert.Null(session.Incident.MapSketches[0].Label);

        vm.RemoveSketchCommand.Execute(null);
        Assert.Empty(session.Incident.MapSketches);
        Assert.Null(vm.SelectedSketch);
    }

    [Fact]
    public void A_name_typed_but_not_confirmed_is_kept_when_the_card_is_left()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.SketchLabel = "Nord";

        vm.MapTappedCommand.Execute(new GeoPoint(48.2, 11.3));

        Assert.Null(vm.SelectedSketch);
        Assert.Equal("Nord", session.Incident.MapSketches[0].Label);
    }

    [Fact]
    public void A_change_from_another_device_does_not_take_away_the_name_being_typed()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.SketchLabel = "No";

        session.AddMapSign("gefahr", "Gefahr", C);
        Assert.Equal("No", vm.SketchLabel);

        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, label: "Süd");
        Assert.Equal("Süd", vm.SketchLabel);
    }

    [Fact]
    public void Removing_asks_first()
    {
        var asked = new List<(string Title, string Text, Action Confirm)>();
        var (session, vm) = Open((title, text, confirm) => asked.Add((title, text, confirm)));
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, label: "Nord");
        vm.MapTappedCommand.Execute(A);

        vm.RemoveSketchCommand.Execute(null);

        var (title, text, confirm) = Assert.Single(asked);
        Assert.Equal(("Von der Karte nehmen?", "„Riegelstellung (Nord)“ wird von der Lagekarte genommen. Fortfahren?"), (title, text));
        Assert.Single(session.Incident.MapSketches);
        confirm();
        Assert.Empty(session.Incident.MapSketches);
    }

    [Fact]
    public void The_map_shows_the_sketches_and_the_drawing_in_progress()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        var drawn = Assert.Single(vm.MapShapes);
        Assert.Equal(SketchMark.Ticks, drawn.Sketch?.Mark);

        Draw(vm, "gefahrenbereich", C);
        Assert.Equal([OverlayShapeKind.Line, OverlayShapeKind.Point], vm.MapShapes.Select(s => s.Kind));
        vm.MapTappedCommand.Execute(A);
        Assert.Equal([OverlayShapeKind.Line, OverlayShapeKind.Line, OverlayShapeKind.Point], vm.MapShapes.Select(s => s.Kind));
        vm.MapTappedCommand.Execute(B);
        Assert.Equal([OverlayShapeKind.Line, OverlayShapeKind.Area, OverlayShapeKind.Point], vm.MapShapes.Select(s => s.Kind));
        Assert.Same(drawn, vm.MapShapes[0]);
        Assert.Equal(3, vm.MapShapes[2].Parts.Count);
    }

    [Fact]
    public void An_unrelated_change_does_not_redraw_the_sketches()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        var redraws = 0;
        vm.PropertyChanged += (_, e) => redraws += e.PropertyName == nameof(vm.MapShapes) ? 1 : 0;

        session.AddMapSign("gefahr", "Gefahr", C);
        Assert.Equal(0, redraws);

        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, points: [A, C]);
        Assert.Equal(1, redraws);
        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, isPlanned: true);
        Assert.Equal(2, redraws);
    }

    [Fact]
    public void A_closed_Einsatz_shows_a_card_but_changes_nothing()
    {
        var (session, _) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        session.Close();
        using var closed = new LagekarteViewModel(session, () => { });

        closed.MapTappedCommand.Execute(A);
        closed.SketchLabel = "Nord";
        closed.RenameSketchCommand.Execute(null);
        closed.RemoveSketchCommand.Execute(null);
        Assert.True(closed.HasSelectedSketch);
        Assert.Null(closed.ActionError);
        Draw(closed, "riegelstellung");

        Assert.False(closed.IsDrawing);
        Assert.Null(Assert.Single(session.Incident.MapSketches).Label);
    }

    [Fact]
    public void The_open_card_shows_a_handle_on_every_point()
    {
        var (session, vm) = Open();
        session.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        Assert.Empty(vm.SketchHandles);

        vm.MapTappedCommand.Execute(A);
        Assert.Equal([A, B, C], vm.SketchHandles.Select(h => h.Position));
        Assert.Equal("Punkt 1 von 3", vm.SketchHandles[0].AutomationName);
        Assert.All(vm.SketchHandles, h => Assert.False(h.IsEinsatzort));

        vm.CloseSketchCommand.Execute(null);
        Assert.Empty(vm.SketchHandles);
    }

    [Fact]
    public void Dragging_a_handle_moves_that_point_once()
    {
        var (session, vm) = Open();
        session.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        vm.MapTappedCommand.Execute(A);
        var entries = session.Incident.Journal.Count;
        var changes = 0;
        session.Changed += () => changes++;

        vm.BeginMarkerDrag(vm.SketchHandles[1], (100, 100), (100, 100));
        Assert.True(vm.ContinueMarkerDrag((150, 100), (_, _) => C));
        Assert.Equal(0, changes);
        Assert.True(vm.EndMarkerDrag((160, 100), (_, _) => D));

        Assert.Equal(1, changes);
        Assert.Equal([A, D, C], session.Incident.MapSketches[0].Points);
        Assert.Equal([A, D, C], vm.SketchHandles.Select(h => h.Position));
        Assert.Equal(entries, session.Incident.Journal.Count);
        Assert.True(vm.HasSelectedSketch);
    }

    [Fact]
    public void The_line_follows_while_dragging()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        var redraws = 0;
        vm.PropertyChanged += (_, e) => redraws += e.PropertyName == nameof(vm.MapShapes) ? 1 : 0;

        vm.BeginMarkerDrag(vm.SketchHandles[1], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        Assert.Equal([A, D], Assert.Single(vm.MapShapes).Parts[0]);
        Assert.Equal(1, redraws);
        Assert.Equal([A, B], session.Incident.MapSketches[0].Points);
    }

    [Fact]
    public void A_moved_point_stays_where_it_was_put_until_the_host_answers()
    {
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        var answers = new List<TaskCompletionSource>();
        using var vm = OpenHeld(local, answers: answers);
        vm.MapTappedCommand.Execute(A);

        MoveHandle(vm, 1, D);
        Assert.Equal([A, D], Assert.Single(vm.MapShapes).Parts[0]);

        // The next point is moved from there, not from what the host still has.
        MoveHandle(vm, 0, C);
        Assert.Equal([C, D], vm.SketchHandles.Select(h => h.Position));

        // A refusal of something else takes nothing back; their own does.
        vm.ChangeRefused();
        Assert.Equal([C, D], vm.SketchHandles.Select(h => h.Position));
        answers.ForEach(a => a.SetResult());
        Assert.Equal([A, B], Assert.Single(vm.MapShapes).Parts[0]);
        Assert.Equal([A, B], vm.SketchHandles.Select(h => h.Position));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Losing_the_pointer_or_leaving_the_map_puts_the_point_back(bool leavesMap)
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.BeginMarkerDrag(vm.SketchHandles[1], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        if (leavesMap)
        {
            vm.EndMarkerDrag((900, 100), (_, _) => null);
        }
        else
        {
            vm.CancelMarkerDrag();
        }

        Assert.Equal([A, B], Assert.Single(vm.MapShapes).Parts[0]);
        Assert.Equal([A, B], vm.SketchHandles.Select(h => h.Position));
        Assert.Equal([A, B], session.Incident.MapSketches[0].Points);
    }

    [Fact]
    public void A_sketch_removed_elsewhere_during_the_drag_ends_it_without_an_error()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.BeginMarkerDrag(vm.SketchHandles[1], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        session.RemoveMapSketch(session.Incident.MapSketches[0].Id);

        Assert.Empty(vm.SketchHandles);
        Assert.False(vm.ContinueMarkerDrag((160, 100), (_, _) => D));
        Assert.False(vm.EndMarkerDrag((160, 100), (_, _) => D));
        Assert.Null(vm.ActionError);
        Assert.Empty(vm.MapShapes);
    }

    [Fact]
    public void A_change_from_another_device_does_not_end_the_drag()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        var handle = vm.SketchHandles[1];
        vm.BeginMarkerDrag(handle, (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        // Its other point, moved elsewhere at the same time, is kept as well.
        session.ChangeMapSketchAsync(session.Incident.MapSketches[0].Id, points: [C, B]);
        Assert.Same(handle, vm.SketchHandles[1]);
        Assert.Equal([C, D], Assert.Single(vm.MapShapes).Parts[0]);
        vm.EndMarkerDrag((160, 100), (_, _) => D);

        Assert.Equal([C, D], session.Incident.MapSketches[0].Points);
    }

    [Fact]
    public void A_tap_on_a_handle_changes_nothing()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.WaterPoints = [new WaterPoint(A, WaterPointKind.Hydrant, "UH 100")];
        vm.SelectedSketch = new SketchCard(session.Incident.MapSketches[0]);

        vm.BeginMarkerDrag(vm.SketchHandles[0], (100, 100), (100, 100));
        Assert.True(vm.EndMarkerDrag((101, 100), (_, _) => A));

        Assert.True(vm.HasSelectedSketch);
        Assert.Null(vm.SelectedWaterPoint);
        Assert.Equal([A, B], session.Incident.MapSketches[0].Points);
    }

    [Fact]
    public void A_locked_einsatz_shows_no_handles()
    {
        var (session, _) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        session.Close();
        using var closed = new LagekarteViewModel(session, () => { });

        closed.MapTappedCommand.Execute(A);

        Assert.True(closed.HasSelectedSketch);
        Assert.Empty(closed.SketchHandles);
    }

    [Fact]
    public void A_drawing_that_comes_back_hides_the_handles_until_it_is_done()
    {
        var (local, _) = Open();
        local.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        using var vm = OpenHeld(local);
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.SelectedSketch = new SketchCard(local.Incident.MapSketches[0]);
        Assert.Equal(3, vm.SketchHandles.Count);

        vm.ChangeRefused();
        Assert.Empty(vm.SketchHandles);

        vm.CancelDrawingCommand.Execute(null);
        Assert.Equal(3, vm.SketchHandles.Count);
    }

    [Fact]
    public void Geplant_is_offered_for_every_kind()
    {
        foreach (var kind in SketchCatalogue.All)
        {
            var (session, vm) = Open();
            session.AddMapSketch(kind.Key, kind.Name, kind.IsArea, [A, B, C]);
            vm.MapTappedCommand.Execute(A);

            vm.TogglePlannedCommand.Execute(null);
            Assert.True(session.Incident.MapSketches[0].IsPlanned);
            Assert.True(vm.SelectedSketch?.IsPlanned);
            Assert.True(Assert.Single(vm.MapShapes).Sketch?.IsPlanned);

            vm.TogglePlannedCommand.Execute(null);
            Assert.False(session.Incident.MapSketches[0].IsPlanned);
        }
    }

    [Fact]
    public void Only_ticks_can_change_sides_and_only_a_rettungsweg_has_arrows()
    {
        foreach (var kind in SketchCatalogue.All)
        {
            var card = new SketchCard(MapSketch.Create(kind.Key, kind.Name, kind.IsArea, [A, B, C], T0, "Muster"));

            Assert.Equal(kind.Key is "riegelstellung" or "brandausbreitung", card.HasSides);
            Assert.Equal(kind.Key == "rettungsweg", card.TakesArrows);
            Assert.False(card.CanTurnArrows);
        }
    }

    [Fact]
    public void The_ticks_change_sides_and_back()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);

        vm.ReverseSketchCommand.Execute(null);
        Assert.True(session.Incident.MapSketches[0].IsReversed);
        Assert.True(Assert.Single(vm.MapShapes).Sketch?.IsReversed);

        vm.ReverseSketchCommand.Execute(null);
        Assert.False(session.Incident.MapSketches[0].IsReversed);
    }

    [Fact]
    public void Arrows_can_be_turned_once_they_are_shown()
    {
        var (session, vm) = Open();
        session.AddMapSketch("rettungsweg", "Rettungsweg", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        Assert.False(vm.SelectedSketch?.CanTurnArrows);

        vm.ToggleArrowsCommand.Execute(null);
        Assert.True(session.Incident.MapSketches[0].HasArrows);
        Assert.True(vm.SelectedSketch?.CanTurnArrows);
        vm.ReverseSketchCommand.Execute(null);
        Assert.True(session.Incident.MapSketches[0].IsReversed);

        vm.ToggleArrowsCommand.Execute(null);
        Assert.False(session.Incident.MapSketches[0].HasArrows);
        Assert.False(vm.SelectedSketch?.CanTurnArrows);
    }

    [Fact]
    public void An_unknown_kind_offers_only_geplant_name_and_removal()
    {
        var card = new SketchCard(MapSketch.Create("gibt-es-noch-nicht", "Neue Linie", false, [A, B], T0, "Muster").With(null, null, null, null, true));

        Assert.Equal((false, false, false), (card.HasSides, card.TakesArrows, card.CanTurnArrows));
    }

    [Fact]
    public void Two_quick_taps_on_geplant_end_where_they_began_on_a_joined_device()
    {
        var sent = new List<bool?>();
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        using var vm = OpenHeld(local, isPlanned => sent.Add(isPlanned));
        vm.MapTappedCommand.Execute(A);

        vm.TogglePlannedCommand.Execute(null);
        Assert.True(vm.SelectedSketch?.IsPlanned);
        vm.TogglePlannedCommand.Execute(null);

        Assert.False(vm.SelectedSketch?.IsPlanned);
        Assert.Equal([true, false], sent);
    }

    [Fact]
    public void A_refused_change_puts_the_card_back()
    {
        var (local, _) = Open();
        local.AddMapSketch("rettungsweg", "Rettungsweg", false, [A, B]);
        var answers = new List<TaskCompletionSource>();
        using var vm = OpenHeld(local, answers: answers);
        vm.MapTappedCommand.Execute(A);
        vm.TogglePlannedCommand.Execute(null);
        vm.ToggleArrowsCommand.Execute(null);
        vm.ReverseSketchCommand.Execute(null);
        MoveHandle(vm, 1, D);
        var look = Assert.Single(vm.MapShapes).Sketch;
        Assert.Equal((true, true, true), (look?.IsPlanned, look?.HasArrows, look?.IsReversed));

        vm.ChangeRefused();
        answers.ForEach(a => a.SetResult());

        var card = Assert.IsType<SketchCard>(vm.SelectedSketch);
        Assert.Equal((false, false, false), (card.IsPlanned, card.HasArrows, card.IsReversed));
        Assert.False(Assert.Single(vm.MapShapes).Sketch?.IsPlanned);
    }

    [Fact]
    public void The_answer_to_one_change_does_not_take_back_the_next()
    {
        var (local, _) = Open();
        local.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        var id = local.Incident.MapSketches[0].Id;
        var answers = new List<TaskCompletionSource>();
        using var vm = OpenHeld(local, answers: answers);
        vm.MapTappedCommand.Execute(A);
        MoveHandle(vm, 0, D);
        MoveHandle(vm, 1, E);
        vm.TogglePlannedCommand.Execute(null);

        // The host has the first one only.
        local.ChangeMapSketchAsync(id, points: [D, B, C]);
        answers[0].SetResult();
        Assert.Equal([D, E, C], vm.SketchHandles.Select(h => h.Position));
        Assert.Equal([D, E, C], Assert.Single(vm.MapShapes).Parts[0]);
        Assert.True(vm.SelectedSketch?.IsPlanned);

        // With all of them answered, another device's change shows again.
        local.ChangeMapSketchAsync(id, points: [D, E, C]);
        local.ChangeMapSketchAsync(id, isPlanned: true);
        answers[1].SetResult();
        answers[2].SetResult();
        local.ChangeMapSketchAsync(id, points: [A, B, C], isPlanned: false);
        Assert.Equal([A, B, C], vm.SketchHandles.Select(h => h.Position));
        Assert.False(vm.SelectedSketch?.IsPlanned);
    }

    [Fact]
    public void A_card_closed_and_opened_again_builds_on_the_change_the_host_has_not_answered()
    {
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        using var vm = OpenHeld(local);
        vm.MapTappedCommand.Execute(A);
        MoveHandle(vm, 0, D);

        vm.CloseSketchCommand.Execute(null);
        Assert.Equal([D, B], Assert.Single(vm.MapShapes).Parts[0]);

        // It is tapped where the map shows it.
        vm.MapTappedCommand.Execute(D);
        MoveHandle(vm, 1, E);
        Assert.Equal([D, E], vm.SketchHandles.Select(h => h.Position));
    }

    [Fact]
    public void A_change_another_device_overtook_does_not_stay_once_it_is_answered()
    {
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        var answers = new List<TaskCompletionSource>();
        using var vm = OpenHeld(local, answers: answers);
        vm.MapTappedCommand.Execute(A);
        MoveHandle(vm, 0, D);

        // This device never sees its own [D, B]: the next Stand it gets has the other's point already.
        local.ChangeMapSketchAsync(local.Incident.MapSketches[0].Id, points: [C, B]);
        Assert.Equal([D, B], vm.SketchHandles.Select(h => h.Position));
        answers[0].SetResult();

        Assert.Equal([C, B], vm.SketchHandles.Select(h => h.Position));
        Assert.Equal([C, B], Assert.Single(vm.MapShapes).Parts[0]);
        MoveHandle(vm, 1, E);
        Assert.Equal([C, E], vm.SketchHandles.Select(h => h.Position));
    }

    [Fact]
    public void An_unrelated_change_does_not_take_back_a_switch_the_host_has_not_answered()
    {
        var (local, _) = Open();
        local.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        local.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [C, D, E]);
        using var vm = OpenHeld(local);
        vm.MapTappedCommand.Execute(A);
        vm.TogglePlannedCommand.Execute(null);

        local.AddMapSign("gefahr", "Gefahr", C);
        Assert.True(vm.SelectedSketch?.IsPlanned);

        // Nor does it reach the next one's card.
        vm.SelectedSketch = new SketchCard(local.Incident.MapSketches[1]);
        local.RemoveMapSign(local.Incident.MapSigns[0].Id);
        Assert.False(vm.SelectedSketch?.IsPlanned);
    }

    [Fact]
    public void A_second_finger_does_not_take_over_the_drag()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        Assert.True(vm.BeginMarkerDrag(vm.SketchHandles[0], (100, 100), (100, 100), pointerId: 1));

        Assert.False(vm.BeginMarkerDrag(vm.SketchHandles[1], (300, 300), (300, 300), pointerId: 2));
        Assert.True(vm.IsDraggedBy(1));
        Assert.False(vm.IsDraggedBy(2));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);
        vm.EndMarkerDrag((150, 100), (_, _) => D);

        Assert.Equal([D, B], session.Incident.MapSketches[0].Points);
        Assert.False(vm.IsDraggedBy(1));
    }

    [Fact]
    public void A_pin_let_go_outside_the_map_goes_back()
    {
        var (session, vm) = Open();
        PlaceSignAndUnit(session);
        vm.BeginMarkerDrag(vm.PlacedSigns[0], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        vm.EndMarkerDrag((900, 100), (_, _) => null);

        Assert.Equal(A, vm.PlacedSigns[0].Position);
        Assert.Equal(A, session.Incident.MapSigns[0].Position);
    }

    [Fact]
    public void A_drawing_that_comes_back_during_a_drag_puts_the_line_back()
    {
        var (local, _) = Open();
        local.AddMapSketch("gefahrenbereich", "Gefahrenbereich", true, [A, B, C]);
        using var vm = OpenHeld(local);
        Draw(vm, "riegelstellung", A, B);
        vm.FinishSketchCommand.Execute(null);
        vm.SelectedSketch = new SketchCard(local.Incident.MapSketches[0]);
        vm.BeginMarkerDrag(vm.SketchHandles[1], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => D);

        vm.ChangeRefused();

        Assert.Equal([A, B, C], vm.MapShapes[0].Parts[0]);
    }

    [Fact]
    public void A_name_being_typed_survives_the_switches()
    {
        var (session, vm) = Open();
        session.AddMapSketch("riegelstellung", "Riegelstellung", false, [A, B]);
        vm.MapTappedCommand.Execute(A);
        vm.SketchLabel = "No";

        vm.TogglePlannedCommand.Execute(null);
        MoveHandle(vm, 1, D);

        Assert.Equal("No", vm.SketchLabel);
    }

    [Fact]
    public void A_locked_einsatz_changes_no_sketch()
    {
        var (session, _) = Open();
        session.AddMapSketch("rettungsweg", "Rettungsweg", false, [A, B]);
        session.Close();
        using var closed = new LagekarteViewModel(session, () => { });
        closed.TogglePlannedCommand.Execute(null);
        closed.MapTappedCommand.Execute(A);

        closed.TogglePlannedCommand.Execute(null);
        closed.ToggleArrowsCommand.Execute(null);
        closed.ReverseSketchCommand.Execute(null);

        Assert.Null(closed.ActionError);
        Assert.False(closed.SelectedSketch?.IsPlanned);
    }

    [Fact]
    public void The_kinds_are_offered_folded_at_first()
    {
        var (_, vm) = Open();
        Assert.Equal(SketchCatalogue.All, vm.SketchKinds);
        Assert.False(vm.IsSketchesExpanded);

        vm.ToggleSketchesCommand.Execute(null);

        Assert.True(vm.IsSketchesExpanded);
    }

    [Fact]
    public void An_unknown_kind_says_so_on_its_card()
    {
        var card = new SketchCard(MapSketch.Create("gibt-es-noch-nicht", "Neue Linie", false, [A, B], T0, "Muster").With("Nord", null, true, null, null));

        Assert.Equal("In dieser Version nicht bekannt · geplant · gezeichnet 30.12. 14:32", card.Detail);
        Assert.Equal(("Neue Linie", "Neue Linie (Nord)"), (card.Name, card.Title));
        Assert.Null(card.Definition);
    }

    private static void Draw(LagekarteViewModel vm, string key, params GeoPoint[] points)
    {
        vm.DrawSketchCommand.Execute(SketchCatalogue.Find(key));
        foreach (var point in points)
        {
            vm.MapTappedCommand.Execute(point);
        }
    }

    private static LagekarteViewModel OpenHeld(LocalIncidentSession local, Action<bool?>? plannedSent = null, List<TaskCompletionSource>? answers = null)
    {
        // An answer set by a test is dealt with before the next line, not on a thread of xUnit's.
        SynchronizationContext.SetSynchronizationContext(null);
        var vm = new LagekarteViewModel(HeldSession.Over(local, plannedSent, answers), () => { });
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(A, 17));
        return vm;
    }

    private static void MoveHandle(LagekarteViewModel vm, int index, GeoPoint to)
    {
        vm.BeginMarkerDrag(vm.SketchHandles[index], (100, 100), (100, 100));
        vm.ContinueMarkerDrag((150, 100), (_, _) => to);
        vm.EndMarkerDrag((150, 100), (_, _) => to);
    }

    private static void PlaceSignAndUnit(LocalIncidentSession session)
    {
        session.AddMapSign("gesperrt", "Gesperrt", A);
        session.AddForceUnit("FF Musterstadt", 9, "Florian Musterstadt 40/1", "Im Einsatz");
        session.PlaceForceUnit(session.Incident.Forces[0].Id, A);
    }

    private (LocalIncidentSession Session, LagekarteViewModel Vm) Open(Action<string, string, Action>? requestConfirm = null)
    {
        var session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(T0),
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new LagekarteViewModel(session, () => { }, requestConfirm: requestConfirm);
        vm.Map.ChangeViewCommand.Execute(new MapViewChange(A, 17));
        _opened.Add(vm);
        return (session, vm);
    }

    // A joined device whose host has not answered yet: a drawing or a change is sent and nothing arrives.
    [SuppressMessage("Performance", "CA1812", Justification = "DispatchProxy creates it, through a class derived at run time.")]
    [SuppressMessage("Performance", "CA1852", Justification = "DispatchProxy creates it, through a class derived at run time.")]
    internal class HeldSession : DispatchProxy
    {
        private IIncidentSession? _inner;
        private Action<bool?>? _plannedSent;
        private List<TaskCompletionSource> _answers = [];

        public static IIncidentSession Over(IIncidentSession inner, Action<bool?>? plannedSent = null, List<TaskCompletionSource>? answers = null)
        {
            var session = Create<IIncidentSession, HeldSession>();
            var held = Assert.IsAssignableFrom<HeldSession>(session);
            (held._inner, held._plannedSent, held._answers) = (inner, plannedSent, answers ?? []);
            return session;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IIncidentSession.ChangeMapSketchAsync))
            {
                // sketchId, label, points, isPlanned, …
                _plannedSent?.Invoke((bool?)args?[3]);
                var answer = new TaskCompletionSource();
                _answers.Add(answer);
                return answer.Task;
            }

            return targetMethod.Name is nameof(IIncidentSession.AddMapSketch) ? null : targetMethod.Invoke(_inner, args);
        }
    }
}
