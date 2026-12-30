using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using LageBuch.AppLogic.Services.Map.Signs;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.Map;
using LageBuch.Sync;

namespace LageBuch.AppLogic.Tests;

/// <summary>Taktische Zeichen on the Lagekarte (#1079).</summary>
public sealed class LagekarteSignTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 27, 14, 32, 0, TimeSpan.FromHours(1));
    private static readonly GeoPoint Hauptstrasse = new(48.1785, 11.2555);
    private static readonly GeoPoint Festwiese = new(48.17633, 11.25881);

    private readonly List<LagekarteViewModel> _opened = new();
    private readonly List<string> _confirms = new();
    private Action<string?>? _created;
    private int _createRequests;

    public void Dispose()
    {
        foreach (var vm in _opened)
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void A_favourite_is_picked_and_the_next_tap_places_it()
    {
        var (session, vm) = Open();

        vm.PlaceSignCommand.Execute(Tile(vm, "gesperrt"));
        Assert.Equal("Auf die Karte tippen: Gesperrt platzieren", vm.PlacingHint);
        Assert.Equal("Für Einsatzkräfte befahrbar", vm.PlacingDetail);
        vm.MapTappedCommand.Execute(Hauptstrasse);

        var sign = Assert.Single(session.Incident.MapSigns);
        Assert.Equal(("gesperrt", "Gesperrt", Hauptstrasse), (sign.Key, sign.Name, sign.Position));
        var marker = Assert.Single(vm.PlacedSigns);
        Assert.False(marker.IsEinsatzort);
        Assert.Equal(Hauptstrasse, Assert.Single(vm.PinPositions));
        Assert.Empty(vm.Markers);
        Assert.Null(session.Incident.Location);
        Assert.False(vm.IsPlacing);
    }

    [Fact]
    public void The_same_sign_can_be_placed_twice()
    {
        var (session, vm) = Open();

        Put(vm, "vollbrand", Hauptstrasse);
        Put(vm, "vollbrand", Festwiese);

        Assert.Equal([Hauptstrasse, Festwiese], session.Incident.MapSigns.Select(s => s.Position));
    }

    [Fact]
    public void A_dragged_sign_moves_and_keeps_its_card_closed()
    {
        var (session, vm) = Open();
        Put(vm, "gesperrt", Hauptstrasse);

        var marker = vm.PlacedSigns[0];
        vm.BeginMarkerDrag(marker, (100, 100), (100, 100));
        Assert.True(vm.ContinueMarkerDrag((160, 100), (_, _) => Festwiese));
        Assert.True(vm.EndMarkerDrag((160, 100), (_, _) => Festwiese));

        Assert.Equal((Festwiese, T0), (session.Incident.MapSigns.Single().Position, session.Incident.MapSigns.Single().PlacedAt));
        Assert.False(vm.HasSelectedSign);
    }

    [Fact]
    public void A_tap_on_a_sign_opens_its_card_and_a_tap_beside_it_closes_it()
    {
        var (_, vm) = Open();
        Put(vm, "gesperrt", Hauptstrasse);

        Tap(vm, 0);

        Assert.NotNull(vm.SelectedSign);
        Assert.Equal("Gesperrt", vm.SelectedSign.Name);
        Assert.Equal("Für Einsatzkräfte befahrbar · gesetzt 27.12. 14:32", vm.SelectedSign.Detail);
        Assert.True(vm.CanTurnSign);
        Assert.True(vm.CanHintSign);

        vm.MapTappedCommand.Execute(Festwiese);
        Assert.Null(vm.SelectedSign);
    }

    [Fact]
    public void A_tap_on_a_sign_while_another_is_picked_places_that_one_there()
    {
        var (session, vm) = Open();
        Put(vm, "gesperrt", Hauptstrasse);
        vm.PlaceSignCommand.Execute(Tile(vm, "gefahr"));

        Tap(vm, 0);

        Assert.Equal(["gesperrt", "gefahr"], session.Incident.MapSigns.Select(s => s.Key));
        Assert.Null(vm.SelectedSign);
    }

    [Fact]
    public void The_card_sets_the_hints_and_turns_a_road_sign_and_follows_the_change()
    {
        var (session, vm) = Open();
        Put(vm, "einbahnstrasse", Hauptstrasse);
        Tap(vm, 0);

        vm.ToggleSuspectedCommand.Execute(null);
        vm.ToggleAcuteCommand.Execute(null);
        vm.TurnSignLeftCommand.Execute(null);
        vm.TurnSignLeftCommand.Execute(null);
        vm.TurnSignRightCommand.Execute(null);

        var sign = session.Incident.MapSigns.Single();
        Assert.Equal((true, true, 345), (sign.IsSuspected, sign.IsAcute, sign.Rotation));
        Assert.NotNull(vm.SelectedSign);
        Assert.Equal("Vermutung · akute Situation · gesetzt 27.12. 14:32", vm.SelectedSign.Detail);

        vm.ToggleSuspectedCommand.Execute(null);
        Assert.False(session.Incident.MapSigns.Single().IsSuspected);
    }

    [Theory]
    [InlineData("gefahr", false, true)]
    [InlineData("vermutung", false, false)]
    [InlineData("akute-situation", false, false)]
    public void The_card_offers_only_what_fits_the_sign(string key, bool turns, bool hints)
    {
        var (_, vm) = Open();
        Put(vm, key, Hauptstrasse);

        Tap(vm, 0);

        Assert.Equal((turns, hints), (vm.CanTurnSign, vm.CanHintSign));
    }

    [Fact]
    public void A_sign_is_taken_off_only_once_confirmed()
    {
        Action? confirm = null;
        var (session, vm) = Open((title, message, confirmed) =>
        {
            _confirms.Add($"{title} {message}");
            confirm = confirmed;
        });
        Put(vm, "gesperrt", Hauptstrasse);
        Tap(vm, 0);

        vm.RemoveSignCommand.Execute(null);
        Assert.Equal("Zeichen von der Karte nehmen? „Gesperrt“ wird von der Lagekarte genommen. Fortfahren?", Assert.Single(_confirms));
        Assert.Single(session.Incident.MapSigns);

        Assert.NotNull(confirm);
        confirm();
        Assert.Empty(session.Incident.MapSigns);
        Assert.Empty(vm.PlacedSigns);
        Assert.Null(vm.SelectedSign);
    }

    [Fact]
    public void A_sign_only_a_later_release_draws_is_shown_by_its_name()
    {
        var (session, vm) = Open();
        session.AddMapSign("gibt-es-noch-nicht", "Neues Zeichen", Hauptstrasse);

        Tap(vm, 0);

        Assert.NotNull(vm.SelectedSign);
        Assert.Null(vm.SelectedSign.Definition);
        Assert.Equal("Neues Zeichen: Zeichen in dieser Version nicht bekannt · gesetzt 27.12. 14:32", vm.SelectedSign.AutomationName);
    }

    [Fact]
    public void The_favourites_beside_the_map_follow_the_stars()
    {
        var favourites = new SignFavourites();
        var (_, vm) = Open(favourites: favourites);
        Assert.Equal(23, vm.Favourites.Count);

        foreach (var key in SignCatalogue.DefaultFavourites)
        {
            favourites.Toggle(key);
        }

        Assert.True(vm.HasNoFavourites);
    }

    [Fact]
    public void The_Bereitstellungsraum_sign_picks_the_only_one_not_on_the_map_yet()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");

        Put(vm, SignCatalogue.BereitstellungsraumKey, Hauptstrasse);

        Assert.Empty(session.Incident.MapSigns);
        Assert.Equal(Hauptstrasse, session.Incident.CommandNodes.Single().Position);
        Assert.Equal(0, _createRequests);
    }

    [Fact]
    public void The_Bereitstellungsraum_sign_asks_which_of_several_is_meant()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Süd");

        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        Assert.False(vm.IsPlacing);
        Assert.Equal(["BR Nord", "BR Süd"], vm.BereitstellungChoices.Select(b => b.Title));

        vm.PlaceBereitstellungCommand.Execute(vm.BereitstellungChoices[1]);
        Assert.False(vm.IsChoosingBereitstellung);
        Assert.Equal("Auf die Karte tippen: BR Süd platzieren", vm.PlacingHint);
    }

    [Fact]
    public void A_choice_dissolved_meanwhile_is_no_longer_offered()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Süd");
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));

        session.DissolveCommandNode(session.Incident.CommandNodes[0].Id);

        Assert.Equal("BR Süd", Assert.Single(vm.BereitstellungChoices).Title);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_a_free_Bereitstellungsraum_one_is_set_up_and_then_picked(bool arrivesBeforeTheDialogCloses)
    {
        var (session, vm) = Open();
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        Assert.Equal(1, _createRequests);
        Assert.NotNull(_created);

        // A joined device closes the dialog first and gets the new one with the host's answer.
        if (arrivesBeforeTheDialogCloses)
        {
            session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
            _created("BR Nord");
        }
        else
        {
            _created("BR Nord");
            Assert.False(vm.IsPlacing);
            session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR West");
            Assert.False(vm.IsPlacing);
            session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        }

        Assert.Equal("Auf die Karte tippen: BR Nord platzieren", vm.PlacingHint);

        // Picked once: a later change of the Einsatz does not pick it again.
        vm.CancelPlacingCommand.Execute(null);
        session.AddCommandNode(CommandNodeKind.Abschnitt, "Abschnitt 1");
        Assert.False(vm.IsPlacing);
    }

    [Fact]
    public void The_favourites_fold_and_start_folded_on_a_phone()
    {
        var (_, vm) = Open();
        Assert.True(vm.IsSignsExpanded);

        vm.ToggleSignsCommand.Execute(null);
        Assert.False(vm.IsSignsExpanded);
        vm.ToggleSignsCommand.Execute(null);
        Assert.True(vm.IsSignsExpanded);

        vm.IsNarrow = true;
        Assert.False(vm.IsSignsExpanded);
    }

    [Fact]
    public void The_card_closes_on_request()
    {
        var (_, vm) = Open();
        Put(vm, "gesperrt", Hauptstrasse);
        Tap(vm, 0);

        vm.CloseSignCommand.Execute(null);

        Assert.False(vm.HasSelectedSign);
    }

    [Fact]
    public void Picking_a_Bereitstellungsraum_drops_the_sign_picked_before()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Süd");
        vm.PlaceSignCommand.Execute(Tile(vm, "gesperrt"));

        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));

        Assert.False(vm.IsPlacing);
        Assert.True(vm.IsChoosingBereitstellung);
    }

    [Fact]
    public void A_new_Bereitstellungsraum_can_be_set_up_instead_of_choosing_one()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Süd");
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.CreateBereitstellungCommand.Execute(null);

        Assert.False(vm.IsChoosingBereitstellung);
        Assert.Contains(nameof(vm.IsChoosingBereitstellung), raised);
        Assert.Equal(1, _createRequests);
    }

    [Fact]
    public void Without_the_Organisations_dialog_a_hint_says_where_to_set_one_up()
    {
        var (session, _) = Open();
        using var vm = new LagekarteViewModel(session, () => { });

        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));

        Assert.Equal("Kein freier Bereitstellungsraum. Unter ORGANISATION einrichten.", vm.ActionError);
        vm.PlaceSignCommand.Execute(Tile(vm, "gesperrt"));
        Assert.Null(vm.ActionError);
    }

    [Fact]
    public void A_closed_Einsatz_sets_up_no_Bereitstellungsraum()
    {
        var (session, _) = Open();
        session.Close();
        using var vm = new LagekarteViewModel(session, () => { }, createBereitstellung: _ => _createRequests++);

        vm.CreateBereitstellungCommand.Execute(null);

        Assert.Equal(0, _createRequests);
    }

    [Fact]
    public void A_Bereitstellungsraum_there_was_before_is_not_taken_for_the_new_one()
    {
        var (session, vm) = Open();
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        vm.CreateBereitstellungCommand.Execute(null);
        Assert.NotNull(_created);

        _created("BR Nord");

        Assert.False(vm.IsPlacing);
    }

    [Fact]
    public void A_disposed_map_no_longer_follows_the_favourites()
    {
        var favourites = new SignFavourites();
        var (_, vm) = Open(favourites: favourites);
        vm.Dispose();

        favourites.Toggle("gefahr");

        Assert.Equal(23, vm.Favourites.Count);
    }

    [Fact]
    public void The_favourites_beside_the_map_are_starred_and_say_what_a_tap_does()
    {
        var (_, vm) = Open();

        Assert.All(vm.Favourites, f => Assert.True(f.IsFavourite));
        Assert.True(Tile(vm, "gesperrt").HasMeaning);
        Assert.False(Tile(vm, "gefahr").HasMeaning);
        Assert.Contains("Für Einsatzkräfte befahrbar", Tile(vm, "gesperrt").Definition.Description, StringComparison.Ordinal);
        Assert.Equal("Gefahr", Tile(vm, "gefahr").Definition.Description);
    }

    [Fact]
    public void Choosing_an_address_ends_the_wait_for_a_new_Bereitstellungsraum()
    {
        var (session, vm) = Open();
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        Assert.NotNull(_created);
        _created("BR Nord");

        vm.ChooseAddressCommand.Execute(new LagekarteAddressRow(new AddressHit("Hauptstraße", "12", "82256", "Fürstenfeldbruck", string.Empty, Festwiese), null));
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");

        Assert.False(vm.IsPlacing);
    }

    [Fact]
    public void A_later_room_of_the_same_name_is_not_picked_after_the_new_one_was_dissolved()
    {
        var (session, vm) = Open();
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        Assert.NotNull(_created);
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        _created("BR Nord");
        Assert.True(vm.IsPlacing);

        session.DissolveCommandNode(session.Incident.CommandNodes.Single().Id);
        session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");

        Assert.False(vm.IsPlacing);
    }

    // Two joined devices set up the same name: the host refuses this one's, before or after the
    // other's room arrived here.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_devices_Bereitstellungsraum_is_not_picked_when_ones_own_was_refused(bool refusedFirst)
    {
        var (session, vm) = Open();
        vm.PlaceSignCommand.Execute(Tile(vm, SignCatalogue.BereitstellungsraumKey));
        Assert.NotNull(_created);
        _created("BR Nord");

        if (refusedFirst)
        {
            vm.ChangeRefused();
            session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
        }
        else
        {
            session.AddCommandNode(CommandNodeKind.Bereitstellung, "BR Nord");
            vm.ChangeRefused();
        }

        Assert.False(vm.IsPlacing);
    }

    [Fact]
    public void A_refusal_of_something_else_leaves_a_picked_sign_alone()
    {
        var (_, vm) = Open();
        vm.PlaceSignCommand.Execute(Tile(vm, "gesperrt"));

        vm.ChangeRefused();

        Assert.True(vm.IsPlacing);
    }

    [Fact]
    public void A_second_tap_before_the_host_answered_takes_the_mark_back()
    {
        var (local, _) = Open();
        local.AddMapSign("gesperrt", "Gesperrt", Hauptstrasse);
        var session = UnansweredSession.Over(local, out var sent);
        using var vm = new LagekarteViewModel(session, () => { });
        Tap(vm, 0);

        vm.ToggleAcuteCommand.Execute(null);
        Assert.True(vm.SelectedSign?.IsAcute);
        vm.ToggleAcuteCommand.Execute(null);
        vm.TurnSignRightCommand.Execute(null);
        vm.TurnSignRightCommand.Execute(null);

        Assert.Equal<(bool?, int?)>([(true, null), (false, null), (null, 15), (null, 15)], sent);

        // Refused: the card says again what the Einsatz has.
        vm.ToggleAcuteCommand.Execute(null);
        vm.ChangeRefused();
        Assert.False(vm.SelectedSign?.IsAcute);
    }

    [Fact]
    public void A_closed_Einsatz_shows_a_signs_card_but_changes_nothing()
    {
        var (session, vm) = Open();
        Put(vm, "gesperrt", Hauptstrasse);
        session.Close();
        using var closed = new LagekarteViewModel(session, () => { });

        Tap(closed, 0);
        closed.ToggleAcuteCommand.Execute(null);
        closed.RemoveSignCommand.Execute(null);
        closed.PlaceSignCommand.Execute(Tile(closed, "gefahr"));

        Assert.True(closed.HasSelectedSign);
        Assert.False(closed.CanHintSign || closed.CanTurnSign || closed.IsPlacing);
        Assert.False(Assert.Single(session.Incident.MapSigns).IsAcute);
    }

    private static SignTile Tile(LagekarteViewModel vm, string key) => vm.Favourites.Single(f => f.Definition.Key == key);

    private static void Put(LagekarteViewModel vm, string key, GeoPoint at)
    {
        vm.PlaceSignCommand.Execute(Tile(vm, key));
        vm.MapTappedCommand.Execute(at);
    }

    private static void Tap(LagekarteViewModel vm, int index)
    {
        vm.BeginMarkerDrag(vm.PlacedSigns[index], (100, 100), (100, 100));
        vm.EndMarkerDrag((101, 100), (_, _) => Festwiese);
    }

    private (LocalIncidentSession Session, LagekarteViewModel Vm) Open(
        Action<string, string, Action>? requestConfirm = null, SignFavourites? favourites = null)
    {
        var session = TestSession.StartNew(
            new FakeStore(),
            new FixedClock(T0),
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new LagekarteViewModel(
            session,
            () => { },
            requestConfirm: requestConfirm,
            signFavourites: favourites,
            createBereitstellung: created =>
            {
                _createRequests++;
                _created = created;
            });
        _opened.Add(vm);
        return (session, vm);
    }

    // A joined device whose host has not answered yet: a change of a sign is sent and nothing moves.
    [SuppressMessage("Performance", "CA1812", Justification = "DispatchProxy creates it, through a class derived at run time.")]
    [SuppressMessage("Performance", "CA1852", Justification = "DispatchProxy creates it, through a class derived at run time.")]
    internal class UnansweredSession : DispatchProxy
    {
        private readonly List<(bool? IsAcute, int? TurnBy)> _sent = new();
        private IIncidentSession? _inner;

        public static IIncidentSession Over(IIncidentSession inner, out IReadOnlyList<(bool? IsAcute, int? TurnBy)> sent)
        {
            var session = Create<IIncidentSession, UnansweredSession>();
            var proxy = Assert.IsAssignableFrom<UnansweredSession>(session);
            proxy._inner = inner;
            sent = proxy._sent;
            return session;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IIncidentSession.ChangeMapSign) && args is [_, _, var acute, var turnBy])
            {
                _sent.Add(((bool?)acute, (int?)turnBy));
                return null;
            }

            return targetMethod.Invoke(_inner, args);
        }
    }
}
