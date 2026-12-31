using System.Net.Sockets;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence;
using LageBuch.Persistence.MasterData;

namespace LageBuch.AppLogic.Tests;

public class IncidentWorkspaceViewModelTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));

    // The rail is built from Stammdaten now, so a test reaches its checklist through the nav
    // items rather than a fixed ChecklistAufbau property.
    private static ChecklistViewModel FirstChecklist(IncidentWorkspaceViewModel vm) =>
        (ChecklistViewModel)vm.NavItems.First(i => i.IsChecklist).Content;

    private static MasterDataSet Md() => MasterDataSet.Empty with { Roles = new[] { new Role("EL") } };

    private static IncidentWorkspaceViewModel EditableWorkspace(IIncidentHostController host)
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            host);
    }

    // #699: a crew must not lose the Rückzugsalarm without noticing, so the workspace shows
    // that the alarms are muted, and follows a change made in ÜBER while the Einsatz is open.
    [Fact]
    public void The_workspace_shows_that_alarms_are_muted_and_follows_a_change()
    {
        var mute = new AlarmMute();
        using var vm = MutableWorkspace(mute);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.False(vm.AlarmsMuted);
        mute.Set(true);

        Assert.True(vm.AlarmsMuted);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.AlarmsMuted), raised);
    }

    [Fact]
    public void A_closed_workspace_stops_listening_to_the_mute_switch()
    {
        var mute = new AlarmMute();
        var vm = MutableWorkspace(mute);
        vm.Dispose();
        var raised = 0;
        vm.PropertyChanged += (_, _) => raised++;

        mute.Set(true);

        Assert.Equal(0, raised);
    }

    private static IncidentWorkspaceViewModel MutableWorkspace(AlarmMute mute)
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new FakeHostController(),
            alarmMute: mute);
    }

    // --- Network sharing --------------------------------------------------------------------
    [Fact]
    public async Task Toggling_sharing_on_starts_the_host_and_offers_its_address_without_a_status_line()
    {
        var host = new FakeHostController(shareHint: "Im Netzwerk: https://192.168.0.5:5859\nAuf diesem Gerät: https://localhost:5859");
        var vm = EditableWorkspace(host);

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.True(host.StartCalled);
        Assert.True(vm.IsSharing);
        Assert.Equal(host.ShareHint, vm.ShareAddress);
        Assert.Equal("7K2Q-M9XD-4HPA", vm.ShareKennung);
        Assert.Null(vm.ShareStatus); // the header line only carries a failure
    }

    [Fact]
    public async Task Stopping_sharing_clears_the_address_the_pin_and_the_kennung()
    {
        var host = new FakeHostController(shareHint: "Im Netzwerk: https://192.168.0.5:5859");
        var vm = EditableWorkspace(host);

        await vm.ToggleSharingCommand.ExecuteAsync(null);
        await vm.ToggleSharingCommand.ExecuteAsync(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.False(vm.IsSharing);
        Assert.Null(vm.ShareAddress);
        Assert.Null(vm.SharePin);
        Assert.Null(vm.ShareKennung);
    }

    [Fact]
    public async Task A_failed_bind_surfaces_in_the_status_line_and_leaves_sharing_off()
    {
        var host = new FakeHostController(failWith: new InvalidOperationException("Only one usage of each socket addr"));
        var vm = EditableWorkspace(host);

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.False(vm.IsSharing);
        Assert.Equal(FailureReasons.SharingFailed, vm.ShareStatus);
        Assert.Null(vm.ShareAddress);
    }

    [Fact]
    public async Task The_share_button_says_what_pressing_it_will_do()
    {
        var vm = EditableWorkspace(new FakeHostController());
        Assert.Equal("IM NETZWERK FREIGEBEN", vm.ShareButtonText);

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.Equal("FREIGABE BEENDEN", vm.ShareButtonText);
    }

    [Fact]
    public void Sharing_is_offered_only_for_an_editable_incident_on_a_platform_that_can_host()
    {
        Assert.True(EditableWorkspace(new FakeHostController()).CanHost);
        Assert.False(ReadOnlyWorkspace(out _, closed: true, host: new FakeHostController()).CanHost);
    }

    // #655: the raw socket text was English, cut off, and nothing the Lagebuchführer could act on.
    [Fact]
    public async Task A_port_already_taken_says_so_in_german_without_the_raw_text()
    {
        var failure = new IOException(
            "Failed to bind to address https://[::]:5859: address already in use.",
            new SocketException((int)SocketError.AddressAlreadyInUse));
        var vm = EditableWorkspace(new FakeHostController(failWith: failure));

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.Equal(FailureReasons.SharingPortInUse, vm.ShareStatus);
        Assert.DoesNotContain("address already in use", vm.ShareStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_network_says_so_in_german()
    {
        var vm = EditableWorkspace(new FakeHostController(failWith: new SocketException((int)SocketError.NetworkUnreachable)));

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.Equal(FailureReasons.SharingNoNetwork, vm.ShareStatus);
    }

    [Fact]
    public async Task Sharing_hands_the_host_the_workspaces_own_master_data()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        // The workspace's own set (Md()), not a re-read of the provider — so what joined clients
        // receive is what this device is actually operating with (#183).
        Assert.NotNull(host.LastMasterData);
        Assert.Equal(new[] { new Role("EL") }, host.LastMasterData!.Roles);
    }

    // #288: the alarm that someone is guessing PINs, and the one way to reopen joins.
    [Fact]
    public async Task Spent_pin_budget_shows_joins_closed_and_a_new_pin_reopens_them()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);

        host.CloseJoins();

        Assert.True(vm.ShareJoinsClosed);
        Assert.Equal("1234", vm.SharePin);

        vm.RenewSharePinCommand.Execute(null);

        Assert.False(vm.ShareJoinsClosed);
        Assert.Equal("5678", vm.SharePin);
    }

    [Fact]
    public async Task Stopping_sharing_clears_joins_closed()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);
        host.CloseJoins();

        await vm.ToggleSharingCommand.ExecuteAsync(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.False(vm.ShareJoinsClosed);
    }

    // #670: every other confirm names what it does; the remove confirm said only "Bestätigen".
    [Fact]
    public void Removing_a_kraft_asks_kraft_entfernen()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Forces.NewBrigade = "FFB Wache 1";
        vm.Forces.NewCallSign = "FFB 1/40/1";
        vm.Forces.NewMannschaftCount = 6;
        vm.Forces.AddForceCommand.Execute(null);

        vm.Forces.Forces[0].RemoveCommand.Execute(null);

        Assert.Equal("Kraft entfernen?", vm.PendingConfirm?.Title);
        Assert.Equal("ENTFERNEN", vm.PendingConfirm?.ConfirmLabel);
    }

    [Fact]
    public void Removing_a_beteiligten_asks_beteiligten_entfernen()
    {
        var vm = NewWorkspace(out _, out _);
        vm.InvolvedParties.NewName = "Erika Beispiel";
        vm.InvolvedParties.AddCommand.Execute(null);

        vm.InvolvedParties.Parties[0].RemoveCommand.Execute(null);

        Assert.Equal("Beteiligten entfernen?", vm.PendingConfirm?.Title);
    }

    [Fact]
    public void Removing_a_datei_asks_datei_entfernen()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        session.Incident.AddFile(clock, new SessionOperator("Müller", "FFB 12/1"), "brand.jpg", "image/jpeg", 10);
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        Assert.Single(vm.Files.Files).RemoveCommand.Execute(null);

        Assert.Equal("Datei entfernen?", vm.PendingConfirm?.Title);
    }

    // #604: the ✕ beside the share info is a small target, and stopping cuts off every joined device
    // mid-Einsatz -- the same blast radius as leaving, which already asks.
    [Fact]
    public async Task Stopping_sharing_asks_first_and_keeps_the_host_running_until_confirmed()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);

        await vm.ToggleSharingCommand.ExecuteAsync(null);

        Assert.Equal("Freigabe beenden?", vm.PendingConfirm!.Title);
        Assert.False(host.StopCalled);
        Assert.True(vm.IsSharing);

        vm.PendingConfirm.ConfirmCommand.Execute(null);

        Assert.True(host.StopCalled);
        Assert.False(vm.IsSharing);
        Assert.Null(vm.PendingConfirm);
    }

    [Fact]
    public async Task Cancelling_the_stop_keeps_sharing()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);
        await vm.ToggleSharingCommand.ExecuteAsync(null);

        vm.PendingConfirm!.CancelCommand.Execute(null);

        Assert.False(host.StopCalled);
        Assert.True(vm.IsSharing);
        Assert.Null(vm.PendingConfirm);
    }

    // The controller outlives the workspace; a disposed workspace must not keep listening to it.
    [Fact]
    public async Task A_disposed_workspace_ignores_a_later_joins_closed()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);

        vm.Dispose();
        host.CloseJoins();

        Assert.False(vm.ShareJoinsClosed);
    }

    // #463: the host controller outlives the workspace, so leaving without stopping it kept the
    // old session served -- clients stayed attached and sharing again showed the old PIN.
    [Fact]
    public async Task Leaving_the_workspace_stops_sharing()
    {
        var host = new FakeHostController();
        var vm = EditableWorkspace(host);
        await vm.ToggleSharingCommand.ExecuteAsync(null);

        await vm.LeaveAsync();

        Assert.True(host.StopCalled);
        Assert.False(host.IsHosting);
        Assert.False(vm.IsSharing);
        Assert.Null(vm.SharePin);
    }

    [Fact]
    public void Leaving_a_joined_incident_says_the_connection_is_dropped()
    {
        var clock = new FixedClock(T0);
        var local = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        using var vm = new IncidentWorkspaceViewModel(
            new SnapshotRoundTrippingSession(local),
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());
        var left = false;

        vm.ConfirmLeaveThen(() => left = true);
        Assert.Equal("Verbindung trennen?", vm.PendingConfirm!.Title);
        Assert.Equal("TRENNEN", vm.PendingConfirm.ConfirmLabel);
        vm.PendingConfirm.ConfirmCommand.Execute(null);

        Assert.True(left);
    }

    private static IncidentWorkspaceViewModel NewWorkspace(out FakeStore store, out FixedClock clock, FakeDialogs? dialogs = null)
    {
        store = new FakeStore();
        clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            dialogs ?? new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter());
    }

    // #762: a joined client removes an attachment, the host applies it and then fails to wipe the
    // bytes. The client gets a 500; the host's Lagebuchführer, who hands this file on, must see it too.
    [Fact]
    public async Task A_joined_clients_removal_whose_bytes_are_not_wiped_is_reported_on_the_host()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        using var vm = new IncidentWorkspaceViewModel(session, clock, new FakeTicker(), Md(), new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController(), new TestPdfExporter());
        await session.AddFileAsync("brand.jpg", "image/jpeg", new byte[] { 1, 2, 3 });
        var file = Assert.Single(session.Incident.Files);
        store.DeleteFailure = new IOException("Datenträger voll");

        // What IncidentHost does for a RemoveFileCommand: the domain removal, then the byte wipe.
        session.Incident.RemoveFile(clock, new SessionOperator("Client"), file.Id);
        await Assert.ThrowsAsync<IOException>(() => session.DeleteFileBytesAsync(Domain.Files.IncidentFile.StorageFileName(file.Id, file.FileName)));

        Assert.Equal(
            "Anhang von einem verbundenen Gerät entfernt, Daten konnten nicht aus der Einsatzdatei gelöscht werden: Datenträger voll",
            vm.Files.ErrorMessage);
    }

    [Fact]
    public async Task A_disposed_workspace_no_longer_reports_a_failed_wipe()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(session, clock, new FakeTicker(), Md(), new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController(), new TestPdfExporter());
        await session.AddFileAsync("brand.jpg", "image/jpeg", new byte[] { 1, 2, 3 });
        var file = Assert.Single(session.Incident.Files);
        store.DeleteFailure = new IOException("Datenträger voll");
        vm.Dispose();

        session.Incident.RemoveFile(clock, new SessionOperator("Client"), file.Id);
        await Assert.ThrowsAsync<IOException>(() => session.DeleteFileBytesAsync(Domain.Files.IncidentFile.StorageFileName(file.Id, file.FileName)));

        Assert.Null(vm.Files.ErrorMessage);
    }

    [Fact]
    public void The_etb_rail_entry_holds_the_journal_and_the_lagemeldung_as_tabs()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.NotNull(NavItemFor(vm, vm.EtbTabs));
        Assert.Null(NavItemFor(vm, vm.Etb));
        Assert.Null(NavItemFor(vm, vm.SituationReports));
        Assert.Same(vm.Etb, vm.EtbTabs.Journal);
        Assert.Same(vm.SituationReports, vm.EtbTabs.SituationReports);
        Assert.Equal(EtbTabsViewModel.JournalTab, vm.EtbTabs.SelectedTabIndex);
    }

    // #962: a Lagemeldung ends up in the ETB, so its fields offer the ETB's Textbausteine.
    [Fact]
    public void The_lagemeldung_offers_the_textbausteine_ticked_for_the_etb()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var md = Md() with
        {
            TextSnippets =
            [
                new TextSnippet("fuk", "Feuer unter Kontrolle", ForTasks: false),
                new TextSnippet("stw", "Stadtwerke verständigen", ForEtb: false),
                new TextSnippet("elw", "Lagemeldung an ELW"),
            ],
        };
        using var vm = new IncidentWorkspaceViewModel(
            session, clock, new FakeTicker(), md, new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController());

        Assert.Equal(["fuk", "elw"], vm.SituationReports.TextSnippets.Select(s => s.Shortcut));
        Assert.Equal(vm.Etb.TextSnippets, vm.SituationReports.TextSnippets);
    }

    [Fact]
    public void Ctrl_l_opens_the_lagemeldung_tab_and_starts_a_draft_when_there_is_none()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.True(vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true)));

        Assert.Same(NavItemFor(vm, vm.EtbTabs), vm.SelectedNavItem);
        Assert.Equal(EtbTabsViewModel.SituationReportTab, vm.EtbTabs.SelectedTabIndex);
        var draft = Assert.Single(vm.SituationReports.Reports);
        Assert.False(draft.IsSent);
        Assert.Same(draft, vm.SituationReports.SelectedReport);
    }

    [Fact]
    public void Ctrl_l_goes_back_to_the_newest_draft_rather_than_starting_another()
    {
        var vm = NewWorkspace(out _, out _);
        vm.SituationReports.NewReportCommand.Execute(null);
        var draft = vm.SituationReports.SelectedReport;
        vm.SituationReports.SelectedReport = null;

        vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true));

        Assert.Single(vm.SituationReports.Reports);
        Assert.Equal(draft?.Id, vm.SituationReports.SelectedReport?.Id);
    }

    [Fact]
    public void Ctrl_n_switches_the_etb_back_to_the_journal()
    {
        var vm = NewWorkspace(out _, out _);
        vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true));

        Assert.True(vm.TryRunShortcut(new KeyChord(ShortcutKey.N, Ctrl: true)));

        Assert.Equal(EtbTabsViewModel.JournalTab, vm.EtbTabs.SelectedTabIndex);
    }

    [Fact]
    public void The_open_etb_tab_survives_a_rebuild()
    {
        var vm = NewWorkspace(out _, out _);
        vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true));
        var before = vm.EtbTabs;

        // Closing goes read-only, which rebuilds every rail entry.
        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.NotSame(before, vm.EtbTabs);
        Assert.Equal(EtbTabsViewModel.SituationReportTab, vm.EtbTabs.SelectedTabIndex);
        Assert.Same(NavItemFor(vm, vm.EtbTabs), vm.SelectedNavItem);
    }

    [Fact]
    public void The_lagemeldung_offers_each_stammdaten_strasse_once_by_its_name_without_the_ort()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.fwincident",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md() with { Streets = [new Street("Am Markt", PostalCode: "12345", Place: "Musterstadt"), new Street("Lindenweg", "Süd", "12345", "Musterstadt"), new Street("Lindenweg", "Nord", "12345", "Musterstadt"), new Street(" ", Place: "Musterstadt")] },
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        Assert.Equal(["Am Markt", "Lindenweg"], vm.SituationReports.LocationOptions);
    }

    [Fact]
    public void Closing_with_a_geraet_still_out_says_how_many_have_not_come_back()
    {
        var vm = NewWorkspace(out _, out _);
        foreach (var (device, to) in new[] { ("Mobilteil 1", "Erika Beispiel"), ("AED", "Max Beispiel") })
        {
            vm.IssuedItems.NewDevice = device;
            vm.IssuedItems.NewIssuedTo = to;
            vm.IssuedItems.AddCommand.Execute(null);
        }

        vm.CloseIncidentCommand.Execute(null);

        Assert.StartsWith("ACHTUNG: 2 Gerät(e) noch nicht zurückgegeben. ", vm.PendingConfirm!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Closing_with_a_trupp_under_air_and_a_geraet_out_names_both()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.fwincident",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        await session.AddScbaTruppAsync("Angriffstrupp", TruppMember.Crew("Beispiel", "Muster"), entryPressure: 300);
        session.StartScbaTrupp(session.Incident.ScbaTrupps[0].Id);
        session.IssueItem("AED", "Max Beispiel", null, null, null);
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.CloseIncidentCommand.Execute(null);

        Assert.Equal(
            "ACHTUNG: 1 Atemschutztrupp(s) noch unter PA. ACHTUNG: 1 Gerät(e) noch nicht zurückgegeben. "
            + "Der Einsatz wird unwiderruflich abgeschlossen und schreibgeschützt. Fortfahren?",
            vm.PendingConfirm!.Message);
    }

    [Fact]
    public void A_rebuild_announces_the_new_ausgabe()
    {
        var vm = NewWorkspace(out _, out _);
        var before = vm.IssuedItems;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.NotSame(before, vm.IssuedItems);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.IssuedItems), changed);
    }

    [Fact]
    public void Closing_once_every_geraet_is_back_carries_no_warning()
    {
        var vm = NewWorkspace(out _, out _);
        vm.IssuedItems.NewDevice = "AED";
        vm.IssuedItems.NewIssuedTo = "Max Beispiel";
        vm.IssuedItems.AddCommand.Execute(null);
        vm.IssuedItems.Items[0].ReturnCommand.Execute(null);

        vm.CloseIncidentCommand.Execute(null);

        Assert.Equal(
            "Der Einsatz wird unwiderruflich abgeschlossen und schreibgeschützt. Fortfahren?",
            vm.PendingConfirm!.Message);
    }

    [Fact]
    public void The_ausgabe_offers_the_stammdaten_geraete()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.fwincident",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md() with { Devices = [new Device("Mobilteil 1", 1), new Device("AED", 1)] },
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        Assert.Equal(["Mobilteil 1", "AED"], vm.IssuedItems.DeviceOptions);
    }

    [Fact]
    public void Ctrl_l_does_nothing_once_the_einsatz_is_closed()
    {
        var vm = NewWorkspace(out _, out _);
        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);
        Assert.Null(vm.PendingConfirm);
        var before = vm.SelectedNavItem;

        Assert.False(vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true)));
        Assert.Same(before, vm.SelectedNavItem);
        Assert.Equal(EtbTabsViewModel.JournalTab, vm.EtbTabs.SelectedTabIndex);
    }

    [Fact]
    public void A_rebuild_announces_the_new_etb_tabs_and_lagemeldung()
    {
        var vm = NewWorkspace(out _, out _);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.Contains(nameof(IncidentWorkspaceViewModel.EtbTabs), changed);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.SituationReports), changed);
    }

    [Fact]
    public void The_buchstabier_helfer_overlay_opens_from_the_etb_and_closes_again()
    {
        var vm = NewWorkspace(out _, out _);

        vm.Etb.OpenSpellingHelperCommand.Execute(null);
        Assert.NotNull(vm.PendingSpellingHelper);

        vm.PendingSpellingHelper.CloseCommand.Execute(null);
        Assert.Null(vm.PendingSpellingHelper);
    }

    [Fact]
    public void Ctrl_l_does_nothing_on_a_read_only_incident()
    {
        var vm = ReadOnlyWorkspace(out _, closed: true);

        Assert.False(vm.TryRunShortcut(new KeyChord(ShortcutKey.L, Ctrl: true)));
        Assert.False(vm.OpenSituationReportCommand.CanExecute(null));
        Assert.Empty(vm.SituationReports.Reports);
    }

    // A read-only-opened workspace over a still-open incident (upgradable via continue-editing).
    private static IncidentWorkspaceViewModel ReadOnlyWorkspace(out FixedClock clock, bool closed = false, IIncidentHostController? host = null)
    {
        var store = new FakeStore();
        clock = new FixedClock(T0);
        var seed = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        if (closed)
        {
            seed.Close();
        }

        var ro = LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch");
        return new IncidentWorkspaceViewModel(
            ro,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            host ?? new NoopIncidentHostController());
    }

    // --- ETB stays live ---------------------------------------------------------------------
    // Entries appended by a module used to sit invisible in the journal until the Einsatz was
    // closed, resumed or reopened, because Etb.Entries was a snapshot taken in BuildChildren and
    // only the ETB tab's own AddEntry inserted into it. Atemschutz has shipped with this.
    [Fact]
    public void An_entry_logged_from_the_kraefte_tab_appears_in_the_etb_immediately()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Etb.HideSystemEntries = false; // this asserts on a System entry, hidden by default (#223)
        var before = vm.Etb.Entries.Count;

        vm.Forces.NewBrigade = "FFB Wache 1";
        vm.Forces.NewCallSign = "FFB 11/1";
        vm.Forces.NewMannschaftCount = 9;
        vm.Forces.AddForceCommand.Execute(null);

        Assert.Equal(before + 1, vm.Etb.Entries.Count);

        // Newest first, matching how the tab renders.
        Assert.Contains("Einheit aufgenommen: FFB Wache 1", vm.Etb.Entries[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_logged_from_the_atemschutz_tab_appears_in_the_etb_immediately()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Etb.HideSystemEntries = false; // this asserts on a System entry, hidden by default (#223)
        var before = vm.Etb.Entries.Count;

        vm.Scba.NewDesignation = "Angriffstrupp";
        vm.Scba.NewTruppfuehrer = "Müller";
        vm.Scba.NewTruppmann = "Schmidt";
        vm.Scba.AddTruppCommand.Execute(null);

        Assert.Equal(before + 1, vm.Etb.Entries.Count);
        Assert.Contains("Angriffstrupp", vm.Etb.Entries[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Completing_a_mandatory_checklist_item_appears_in_the_etb_immediately()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("Blaulicht aus?", true) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());
        vm.Etb.HideSystemEntries = false; // this asserts on a System entry, hidden by default (#223)
        var before = vm.Etb.Entries.Count;

        FirstChecklist(vm).Items[0].IsDone = true;

        Assert.Equal(before + 1, vm.Etb.Entries.Count);
        Assert.Equal("Checkliste Aufbau abgeschlossen: alle Pflichtpunkte erledigt", vm.Etb.Entries[0].Text);
    }

    [Fact]
    public void Repeated_saves_do_not_duplicate_etb_rows()
    {
        // Sync runs on every OnChanged, so it has to be idempotent -- a Bemerkung edit alone
        // triggers it without adding a journal entry.
        var vm = NewWorkspace(out _, out _);
        vm.Forces.NewBrigade = "FFB Wache 1";
        vm.Forces.NewCallSign = "FFB 11/1";
        vm.Forces.NewMannschaftCount = 9;
        vm.Forces.AddForceCommand.Execute(null);
        var after = vm.Etb.Entries.Count;

        vm.Forces.Forces[0].Notes = "über DLK angefordert";
        vm.Forces.Forces[0].Notes = "über DLK angefordert, Wasser ab";

        Assert.Equal(after, vm.Etb.Entries.Count);
    }

    [Fact]
    public void Typing_in_the_etb_tab_still_lists_the_entry_once()
    {
        var vm = NewWorkspace(out _, out _);
        var before = vm.Etb.Entries.Count;

        vm.Etb.NewText = "Lagemeldung erhalten";
        vm.Etb.AddEntryCommand.Execute(null);

        Assert.Equal(before + 1, vm.Etb.Entries.Count);
        Assert.Equal("Lagemeldung erhalten", vm.Etb.Entries[0].Text);
    }

    [Fact]
    public void Editing_a_child_autosaves()
    {
        var vm = NewWorkspace(out var store, out _);
        var before = store.SaveCount;
        vm.Etb.NewText = "Meldung";
        vm.Etb.AddEntryCommand.Execute(null);

        Assert.True(store.SaveCount > before);
        Assert.NotNull(vm.LastSavedAt);
    }

    [Fact]
    public void Setting_IncidentNumberInput_directly_does_not_write_back()
    {
        // IncidentNumberInput is a display projection; the only write-back path is the
        // Einsatzdaten dialog below (#69) -- assigning the bound property directly (as a plain
        // data-bound control would) must not autosave or mutate the domain.
        var vm = NewWorkspace(out var store, out _);
        var before = store.SaveCount;

        vm.IncidentNumberInput = "B 4242";

        Assert.Equal(before, store.SaveCount);
        Assert.Null(store.Load("/x.lagebuch").Incident.IncidentNumber);
    }

    [Fact]
    public void Incident_number_input_seeded_from_existing_value()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var seed = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        seed.Incident.SetIncidentNumber(new Domain.ValueObjects.IncidentNumber("B 99"));
        seed.Save();
        var reopened = LocalIncidentSession.Open(store, clock, "/x.lagebuch", new SessionOperator("Müller"));

        var vm = new IncidentWorkspaceViewModel(
            reopened,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        Assert.Equal("B 99", vm.IncidentNumberInput);
    }

    // --- Header hero + Einsatzdaten dialog (#69) ---------------------------------------------
    private static IncidentWorkspaceViewModel WorkspaceWith(
        out FakeStore store,
        string? keyword = null,
        Domain.ValueObjects.IncidentNumber? number = null,
        MasterDataSet? masterData = null,
        FakeRegionPackLibrary? mapPacks = null)
    {
        store = new FakeStore();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>(),
            number,
            keyword: keyword);
        return new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            masterData ?? Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            mapPacks: mapPacks);
    }

    [Fact]
    public void Saving_an_address_in_the_dialog_marks_the_Einsatzort_on_the_Karte()
    {
        var marktplatz = new Domain.ValueObjects.GeoPoint(48.1785, 11.2555);
        var mapPacks = new FakeRegionPackLibrary();
        mapPacks.Preinstall(FakeRegionPackLibrary.Pack("ffb", "Landkreis Fürstenfeldbruck"));
        mapPacks.Addresses["ffb"] = [new("Hauptstraße", "12", "82256", "Fürstenfeldbruck", string.Empty, marktplatz)];
        var vm = WorkspaceWith(out _, mapPacks: mapPacks);

        vm.EditIncidentDataCommand.Execute(null);
        var dialog = vm.PendingIncidentDataDialog!;
        dialog.Street = "Hauptstraße";
        dialog.HouseNumber = "12";
        dialog.SaveCommand.Execute(null);

        Assert.Equal(marktplatz, vm.Lagekarte.Map.Center);
        Assert.True(vm.Lagekarte.HasEinsatzort);
    }

    [Fact]
    public void HeroText_shows_the_keyword_when_set()
    {
        var vm = WorkspaceWith(out _, keyword: "B3P");

        Assert.Equal("B3P", vm.HeroText);
        Assert.False(vm.HasEinsatznummer);
        Assert.False(vm.ShowEinsatznummerChip);
        Assert.True(vm.HasIncidentData);
    }

    [Fact]
    public void HeroText_falls_back_to_the_einsatznummer_when_there_is_no_keyword()
    {
        var vm = WorkspaceWith(out _, number: new Domain.ValueObjects.IncidentNumber("B 1.2 260715 123"));

        Assert.Equal("B 1.2 260715 123", vm.HeroText);

        // The number is already the hero -- no redundant chip alongside it.
        Assert.True(vm.HasEinsatznummer);
        Assert.False(vm.ShowEinsatznummerChip);
        Assert.True(vm.HasIncidentData);
    }

    [Fact]
    public void HeroText_falls_back_to_a_placeholder_when_neither_is_set()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.Equal("Unbenannter Einsatz", vm.HeroText);

        // Nothing known yet -- the header offers the "add" affordance instead of the pencil so
        // the data isn't permanently un-enterable (#250).
        Assert.False(vm.HasEinsatznummer);
        Assert.False(vm.ShowEinsatznummerChip);
        Assert.False(vm.HasIncidentData);
        Assert.False(vm.ShowAddressLine);
    }

    [Fact]
    public void Chip_shows_when_both_keyword_and_number_are_set()
    {
        var vm = WorkspaceWith(out _, keyword: "B3P", number: new Domain.ValueObjects.IncidentNumber("B 99"));

        Assert.Equal("B3P", vm.HeroText);
        Assert.True(vm.ShowEinsatznummerChip);
        Assert.Equal("B 99", vm.IncidentNumberInput);
    }

    [Fact]
    public void Address_line_is_seeded_from_the_incident_and_joins_street_and_district()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var seed = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        seed.SetAddress("Hauptstr. 12", "FFB");
        var reopened = LocalIncidentSession.Open(store, clock, "/x.lagebuch", new SessionOperator("Müller"));

        var vm = new IncidentWorkspaceViewModel(
            reopened,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        Assert.Equal("Hauptstr. 12, FFB", vm.AddressDisplay);
        Assert.True(vm.ShowAddressLine);
        Assert.True(vm.HasIncidentData);
    }

    [Fact]
    public void EditIncidentData_opens_the_dialog_seeded_from_the_incident()
    {
        var vm = WorkspaceWith(out _, keyword: "B3P");

        vm.EditIncidentDataCommand.Execute(null);

        Assert.NotNull(vm.PendingIncidentDataDialog);
        Assert.Equal("B3P", vm.PendingIncidentDataDialog!.Keyword);
    }

    [Theory]
    [InlineData("B 1.2 {JJMMTT} {NNN}", "B 1.2 260622 ")]
    [InlineData("B {XYZ}", null)]
    [InlineData(null, null)]
    public void EditIncidentData_pre_fills_the_number_from_the_stammdaten_format(string? template, string? expected)
    {
        var md = Md() with { Settings = IncidentSettings.Defaults with { IncidentNumberFormat = template } };
        var vm = WorkspaceWith(out _, masterData: md);

        vm.EditIncidentDataCommand.Execute(null);

        Assert.Equal(expected, vm.PendingIncidentDataDialog!.IncidentNumber);
    }

    [Fact]
    public void Saving_the_dialog_refreshes_the_header_and_closes_the_overlay()
    {
        var vm = WorkspaceWith(out var store, keyword: "B3P");

        vm.EditIncidentDataCommand.Execute(null);
        var dialog = vm.PendingIncidentDataDialog!;
        dialog.Keyword = "B4";
        dialog.IncidentNumber = "B 1.2 260715 123";
        dialog.Street = "Hauptstr. 12";
        dialog.District = "FFB";
        dialog.SaveCommand.Execute(null);

        Assert.Null(vm.PendingIncidentDataDialog);
        Assert.Equal("B4", vm.HeroText);
        Assert.Equal("B 1.2 260715 123", vm.IncidentNumberInput);
        Assert.True(vm.ShowEinsatznummerChip);
        Assert.Equal("Hauptstr. 12, FFB", vm.AddressDisplay);
        Assert.True(vm.ShowAddressLine);
        Assert.NotNull(vm.LastSavedAt);
        Assert.Equal("B 1.2 260715 123", store.Load("/x.lagebuch").Incident.IncidentNumber!.Value);
    }

    [Fact]
    public void Cancelling_the_dialog_closes_it_without_mutating()
    {
        var vm = WorkspaceWith(out var store, keyword: "B3P");

        vm.EditIncidentDataCommand.Execute(null);
        vm.PendingIncidentDataDialog!.Keyword = "B4";
        vm.PendingIncidentDataDialog!.CancelCommand.Execute(null);
        vm.PendingIncidentDataDialog!.ConfirmDiscardCommand.Execute(null); // #652: typed fields ask first

        Assert.Null(vm.PendingIncidentDataDialog);
        Assert.Equal("B3P", vm.HeroText);
        Assert.Equal("B3P", store.Load("/x.lagebuch").Incident.Keyword);
    }

    [Fact]
    public void Editing_the_einsatzdaten_is_blocked_on_a_readonly_workspace()
    {
        var vm = ReadOnlyWorkspace(out _, closed: true);

        Assert.False(vm.CanEditIncidentData);
        Assert.False(vm.EditIncidentDataCommand.CanExecute(null));
    }

    [Fact]
    public void All_signs_open_over_the_workspace_and_the_chosen_one_is_ready_to_place()
    {
        using var vm = NewWorkspace(out _, out _);

        vm.Lagekarte.OpenSignPickerCommand.Execute(null);
        Assert.NotNull(vm.PendingSignPicker);
        vm.PendingSignPicker.Query = "Gesperrt";
        vm.PendingSignPicker.PickCommand.Execute(vm.PendingSignPicker.Signs[0]);

        Assert.Null(vm.PendingSignPicker);
        Assert.Equal("Auf die Karte tippen: Gesperrt platzieren", vm.Lagekarte.PlacingHint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_Bereitstellungsraum_sign_sets_one_up_in_the_Organisations_dialog(bool saved)
    {
        using var vm = NewWorkspace(out _, out _);
        vm.Lagekarte.PlaceSignCommand.Execute(vm.Lagekarte.Favourites.Single(f => f.Name == "Bereitstellungsraum"));
        Assert.NotNull(vm.PendingCommandNodeDialog);
        Assert.Equal("Bereitstellung einrichten", vm.PendingCommandNodeDialog.Title);

        var command = saved ? vm.PendingCommandNodeDialog.SaveCommand : vm.PendingCommandNodeDialog.CancelCommand;
        command.Execute(null);

        Assert.Null(vm.PendingCommandNodeDialog);
        Assert.Equal(saved ? "Auf die Karte tippen: Bereitstellung platzieren" : null, vm.Lagekarte.PlacingHint);
    }

    // The host refused the drawing, so it is open again when the dialog takes its place.
    [Fact]
    public void Cancelling_a_new_Bereitstellungsraum_gives_a_returned_drawing_back()
    {
        var clock = new FixedClock(T0);
        var local = TestSession.StartNew(new FakeStore(), clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        using var vm = new IncidentWorkspaceViewModel(LagekarteSketchTests.HeldSession.Over(local), clock, new FakeTicker(), Md(), new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController(), new TestPdfExporter());
        var map = vm.Lagekarte;
        map.DrawSketchCommand.Execute(map.SketchKinds.Single(k => k.Key == "riegelstellung"));
        map.AddSketchPointAtCenterCommand.Execute(null);
        map.MapTappedCommand.Execute(new GeoPoint(48.17633, 11.25881));
        map.FinishSketchCommand.Execute(null);
        map.ChangeRefused();
        Assert.Equal(2, map.Draft?.Points.Count);

        map.PlaceSignCommand.Execute(map.Favourites.Single(f => f.Name == "Bereitstellungsraum"));
        Assert.NotNull(vm.PendingCommandNodeDialog);
        Assert.False(map.IsDrawing);
        vm.PendingCommandNodeDialog.CancelCommand.Execute(null);

        Assert.Equal(2, map.Draft?.Points.Count);
        Assert.True(map.FinishSketchCommand.CanExecute(null));
    }

    [Fact]
    public void The_boards_dialog_is_hosted_as_an_overlay_until_it_closes()
    {
        var vm = NewWorkspace(out _, out _);

        vm.Leadership.AddAbschnittCommand.Execute(null);

        Assert.NotNull(vm.PendingCommandNodeDialog);
        Assert.Equal("Abschnitt bilden", vm.PendingCommandNodeDialog!.Title);

        vm.PendingCommandNodeDialog.SaveCommand.Execute(null);

        Assert.Null(vm.PendingCommandNodeDialog);
        Assert.Single(vm.Leadership.Sections);
    }

    [Fact]
    public void The_boards_person_dialog_is_hosted_as_an_overlay_until_it_closes()
    {
        var vm = NewWorkspace(out _, out _);

        vm.Leadership.El.SetLeiterCommand.Execute(null);

        Assert.NotNull(vm.PendingLeadershipPersonDialog);
        Assert.Equal("EL festlegen", vm.PendingLeadershipPersonDialog!.Title);

        vm.PendingLeadershipPersonDialog.Role = "EL";
        vm.PendingLeadershipPersonDialog.PersonName = "Mustermann, Max";
        vm.PendingLeadershipPersonDialog.SaveCommand.Execute(null);

        Assert.Null(vm.PendingLeadershipPersonDialog);
        Assert.Equal("Mustermann, Max", vm.Leadership.El.Leiter?.PersonName);
    }

    [Fact]
    public void Funktionens_bearbeiten_is_hosted_as_an_overlay_until_it_closes()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Roles.NewRole = "S2 Lage";
        vm.Roles.NewPersonName = "Musterfru, Erika";
        vm.Roles.AddRoleCommand.Execute(null);

        vm.Roles.Roles.Single().BeginEditCommand.Execute(null);

        var dialog = Assert.IsType<RoleAssignmentDialogViewModel>(vm.PendingRoleAssignmentDialog);
        dialog.PersonName = "Musterfrau, Erika";
        dialog.SaveCommand.Execute(null);

        Assert.Null(vm.PendingRoleAssignmentDialog);
        Assert.Equal("Musterfrau, Erika", vm.Roles.Roles.Single().PersonName);

        vm.Roles.Roles.Single().BeginEditCommand.Execute(null);
        Assert.NotNull(vm.PendingRoleAssignmentDialog);
        vm.Dispose();
        Assert.Null(vm.PendingRoleAssignmentDialog);
    }

    [Fact]
    public void A_replaced_or_dropped_person_dialog_stops_following_the_session()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Leadership.El.SetLeiterCommand.Execute(null);
        var first = vm.PendingLeadershipPersonDialog!;
        var raised = 0;
        first.PropertyChanged += (_, _) => raised++;

        vm.Leadership.AddFachberaterCommand.Execute(null);
        var second = vm.PendingLeadershipPersonDialog!;
        second.Role = "Fachberater THW";
        second.PersonName = "Mustermann, Max";
        second.SaveCommand.Execute(null);

        Assert.Equal(0, raised);

        vm.Leadership.AddFachberaterCommand.Execute(null);
        Assert.NotNull(vm.PendingLeadershipPersonDialog);
        vm.Dispose();
        Assert.Null(vm.PendingLeadershipPersonDialog);
    }

    [Fact]
    public void CloseIncident_prompts_for_confirmation_before_closing()
    {
        var vm = NewWorkspace(out _, out _);
        Assert.True(vm.CloseIncidentCommand.CanExecute(null));

        vm.CloseIncidentCommand.Execute(null);

        // Nothing closed yet — a confirmation overlay is presented.
        Assert.NotNull(vm.PendingConfirm);
        Assert.False(vm.IsReadOnly);
    }

    [Fact]
    public void Confirming_close_makes_workspace_readonly_and_disables_edits()
    {
        var vm = NewWorkspace(out _, out _);
        vm.CloseIncidentCommand.Execute(null);

        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.Null(vm.PendingConfirm);
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CloseIncidentCommand.CanExecute(null));
        Assert.True(vm.Etb.IsReadOnly);
        Assert.False(vm.Etb.AddEntryCommand.CanExecute(null));
        Assert.True(FirstChecklist(vm).IsReadOnly);
        Assert.True(FirstChecklist(vm).Items[0].IsReadOnly);
    }

    // The closing entry is appended after the ETB grid is already populated, so it only
    // shows up because PerformClose rebuilds the children. Guards that rebuild.
    [Fact]
    public void Confirming_close_shows_the_closing_entry_in_the_etb_grid()
    {
        var vm = NewWorkspace(out _, out _);
        vm.CloseIncidentCommand.Execute(null);

        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        // Rebuilt by the close, so this must be set on the *new* Etb instance -- these are System
        // entries, hidden by default (#223).
        vm.Etb.HideSystemEntries = false;

        // Newest-first grid: the closing entry sits above the opening one.
        Assert.Equal("Einsatz abgeschlossen", vm.Etb.Entries[0].Text);
        Assert.Equal("Einsatz begonnen", vm.Etb.Entries[1].Text);
    }

    [Fact]
    public void Continuing_editing_shows_the_resume_entry_in_the_etb_grid()
    {
        var vm = ReadOnlyWorkspace(out _);
        vm.ContinueEditingCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);

        vm.ConfirmPendingPrompt();

        // Rebuilt by resuming, so this must be set on the *new* Etb instance -- it's a System
        // entry, hidden by default (#223).
        vm.Etb.HideSystemEntries = false;

        Assert.Equal("Bearbeitung fortgesetzt", vm.Etb.Entries[0].Text);
        Assert.Equal("Schmidt", vm.Etb.Entries[0].EnteredBy);
    }

    [Fact]
    public void Cancelling_close_leaves_incident_open()
    {
        var vm = NewWorkspace(out _, out _);
        vm.CloseIncidentCommand.Execute(null);

        vm.PendingConfirm!.CancelCommand.Execute(null);

        Assert.Null(vm.PendingConfirm);
        Assert.False(vm.IsReadOnly);
        Assert.True(vm.CloseIncidentCommand.CanExecute(null));
    }

    // ExportPdfCommand is synchronous -- it only opens the section-selection dialog (#262); the
    // actual generate/write/share work is the dialog's own awaitable ExportCommand.
    [Fact]
    public void ExportPdf_opens_the_section_selection_dialog()
    {
        var vm = NewWorkspace(out _, out _);

        vm.ExportPdfCommand.Execute(null);

        Assert.NotNull(vm.PendingPdfExportOptions);
        Assert.All(vm.PendingPdfExportOptions!.Items, i => Assert.True(i.IsSelected));
    }

    // The Einsatznummer is usually unknown until ILS calls back (#69), so falling back to it for
    // the suggested export name meant most exports proposed the literal "Einsatz.pdf" -- the
    // incident already has a name (its own .lagebuch file), so the export reuses that behind an
    // "Einsatz-" prefix that says what the file is.
    [Fact]
    public async Task ExportPdf_suggests_Einsatz_followed_by_the_incidents_own_file_name()
    {
        var dialogs = new FakeDialogs { ExportPath = null };
        var vm = NewWorkspace(out _, out _, dialogs);

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        Assert.Equal("Einsatz-x.pdf", dialogs.LastSuggestedExportName);
    }

    [Fact]
    public async Task ExportPdf_writes_file_when_path_chosen()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.pdf");
        var dialogs = new FakeDialogs { ExportPath = exportPath };
        var vm = NewWorkspace(out _, out _, dialogs);

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        Assert.True(File.Exists(exportPath));
        var bytes = await File.ReadAllBytesAsync(exportPath);
        Assert.Equal(0x25, bytes[0]); // %PDF
        Assert.Null(vm.PendingPdfExportOptions); // overlay closes once the export completes

        // The status line shows just the file name -- the full path is too long for the footer
        // (#262 follow-up) and lives in ExportStatusDetail (a tooltip) instead.
        Assert.Contains(Path.GetFileName(exportPath), vm.ExportStatus, StringComparison.Ordinal);
        Assert.DoesNotContain(Path.GetTempPath(), vm.ExportStatus, StringComparison.Ordinal);
        Assert.Equal(exportPath, vm.ExportStatusDetail);
        File.Delete(exportPath);
    }

    // Nothing in the app today lets a stale dialog outlive its slot, but PdfExportOptionsViewModel
    // is the first overlay whose Closed can fire well after a newer one has replaced it in
    // PendingPdfExportOptions (its Export command awaits real async work). The Closed handler must
    // only clear the overlay it was registered for.
    [Fact]
    public void A_stale_dialogs_close_does_not_clear_a_newer_dialog()
    {
        var vm = NewWorkspace(out _, out _);
        vm.ExportPdfCommand.Execute(null);
        var dialog1 = vm.PendingPdfExportOptions;

        vm.ExportPdfCommand.Execute(null); // orphans dialog1, opens dialog2 in its place
        var dialog2 = vm.PendingPdfExportOptions;
        Assert.NotSame(dialog1, dialog2);

        dialog1!.CancelCommand.Execute(null); // the orphaned dialog belatedly closes

        Assert.Same(dialog2, vm.PendingPdfExportOptions);
    }

    [Fact]
    public async Task ExportPdf_does_nothing_when_the_save_dialog_is_cancelled()
    {
        var dialogs = new FakeDialogs { ExportPath = null };
        var vm = NewWorkspace(out _, out _, dialogs);

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null); // should not throw

        Assert.Null(vm.ExportStatus);
    }

    [Fact]
    public async Task ExportPdf_omits_deselected_sections()
    {
        var dialogs = new FakeDialogs();
        var vm = NewWorkspace(out _, out _, dialogs);
        vm.Forces.NewBrigade = "FFB Wache 1";
        vm.Forces.NewCallSign = "FFB 11/1";
        vm.Forces.NewMannschaftCount = 9;
        vm.Forces.AddForceCommand.Execute(null);

        var pathAll = Path.Join(Path.GetTempPath(), $"export-all-{Guid.NewGuid():N}.pdf");
        dialogs.ExportPath = pathAll;
        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        var pathReduced = Path.Join(Path.GetTempPath(), $"export-reduced-{Guid.NewGuid():N}.pdf");
        dialogs.ExportPath = pathReduced;
        vm.ExportPdfCommand.Execute(null);
        vm.PendingPdfExportOptions!.Items.Single(i => i.Section == IncidentPdfSections.Forces).IsSelected = false;
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        try
        {
            var allBytes = await File.ReadAllBytesAsync(pathAll);
            var reducedBytes = await File.ReadAllBytesAsync(pathReduced);
            Assert.True(
                reducedBytes.Length < allBytes.Length,
                $"Expected deselecting Kräfte to shrink the PDF (all={allBytes.Length}, reduced={reducedBytes.Length}).");
        }
        finally
        {
            File.Delete(pathAll);
            File.Delete(pathReduced);
        }
    }

    // Android hands the written PDF to its share sheet; the desktop's hook does nothing.
    [Fact]
    public async Task A_written_pdf_is_handed_to_the_share_hook()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.pdf");
        var dialogs = new FakeDialogs { ExportPath = exportPath };
        var clock = new FixedClock(T0);
        var vm = new IncidentWorkspaceViewModel(
            TestSession.StartNew(
                new FakeStore(),
                clock,
                new SessionOperator("Müller"),
                "/x.lagebuch",
                new[] { ("A?", false) },
                Array.Empty<(string, bool)>()),
            clock,
            new FakeTicker(),
            Md(),
            dialogs,
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter());
        try
        {
            vm.ExportPdfCommand.Execute(null);
            await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

            Assert.Equal(exportPath, dialogs.SharedPath);
            Assert.Equal("application/pdf", dialogs.SharedMimeType);
        }
        finally
        {
            File.Delete(exportPath);
        }
    }

    // #655: writing into a folder that is not there is the one write failure every platform can
    // produce on demand, so it stands in for the I/O path through the real File.WriteAllBytesAsync.
    [Fact]
    public async Task A_pdf_that_cannot_be_written_says_why_in_german()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}", "export.pdf");
        var vm = new IncidentWorkspaceViewModel(
            TestSession.StartNew(
                new FakeStore(),
                new FixedClock(T0),
                new SessionOperator("Müller"),
                "/x.lagebuch",
                new[] { ("A?", false) },
                Array.Empty<(string, bool)>()),
            new FixedClock(T0),
            new FakeTicker(),
            Md(),
            new FakeDialogs { ExportPath = exportPath },
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter());

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        Assert.Equal(FailureReasons.ExportFolderMissing, vm.ExportStatus);
        Assert.Null(vm.ExportStatusDetail);
    }

    [Fact]
    public async Task A_failing_exporter_surfaces_in_ExportStatus_and_does_not_throw()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.pdf");
        var dialogs = new FakeDialogs { ExportPath = exportPath };
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            dialogs,
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new ThrowingPdfExporter());

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null); // must not throw

        Assert.Equal(FailureReasons.ExportFailed, vm.ExportStatus);
        Assert.DoesNotContain("Datenträger voll", vm.ExportStatus, StringComparison.Ordinal); // the raw text
        Assert.False(File.Exists(exportPath));
        Assert.Null(vm.PendingPdfExportOptions); // overlay still closes on failure
        Assert.Null(vm.ExportStatusDetail); // nothing to point a tooltip at -- the export failed
    }

    [Fact]
    public async Task Exported_path_and_time_are_persisted_via_ILastPdfExportStore()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.pdf");
        var dialogs = new FakeDialogs { ExportPath = exportPath };
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var lastExportStore = new FakeLastPdfExportStore();
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            dialogs,
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter(),
            lastExportStore);

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        Assert.Equal(exportPath, lastExportStore.SetPath);
        Assert.Equal(T0, lastExportStore.SetAt);
        File.Delete(exportPath);
    }

    [Fact]
    public void ExportStatus_is_seeded_from_the_last_persisted_export_on_open()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var lastExportStore = new FakeLastPdfExportStore(new LastPdfExport("/einsaetze/alt.pdf", T0.AddHours(-1)));

        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter(),
            lastExportStore);

        Assert.Contains("alt.pdf", vm.ExportStatus, StringComparison.Ordinal);
        Assert.DoesNotContain("/einsaetze", vm.ExportStatus, StringComparison.Ordinal);
        Assert.Equal("/einsaetze/alt.pdf", vm.ExportStatusDetail);
    }

    // A platform whose exporter can't render (e.g. Android -- QuestPDF doesn't support it, see
    // QuestPDF/QuestPDF#1432) hides the button instead of exposing one that would just throw (#184).
    [Fact]
    public void CanExport_is_false_when_the_platform_cannot_render_pdfs()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new NoopIncidentPdfExporter());

        Assert.False(vm.CanExport);
    }

    [Fact]
    public void CanExport_is_true_when_local_and_the_platform_can_render_pdfs()
    {
        var vm = NewWorkspace(out _, out _);
        Assert.True(vm.CanExport);
    }

    // A joined client's workspace: the snapshot double stands in for RemoteIncidentSession
    // (IsRemote, not a LocalIncidentSession), without a network.
    private static IncidentWorkspaceViewModel ClientWorkspace(FakeDialogs? dialogs = null, string? remoteHost = null)
    {
        var clock = new FixedClock(T0);
        var host = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(
            new SnapshotRoundTrippingSession(host),
            clock,
            new FakeTicker(),
            Md(),
            dialogs ?? new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            new TestPdfExporter(),
            remoteHost: remoteHost);
    }

    [Fact]
    public void A_joined_client_warns_once_its_clock_is_half_a_minute_off_the_hosts()
    {
        var vm = ClientWorkspace();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.HostClockOffset = TimeSpan.FromSeconds(29);
        Assert.Null(vm.ClockSkewWarning);

        vm.HostClockOffset = TimeSpan.FromSeconds(30);
        Assert.Equal("Geräteuhr geht 30 s nach", vm.ClockSkewWarning);

        vm.HostClockOffset = TimeSpan.FromMinutes(-3);
        Assert.Equal("Geräteuhr geht 3 min vor", vm.ClockSkewWarning);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.ClockSkewWarning), raised);

        vm.HostClockOffset = TimeSpan.Zero;
        Assert.Null(vm.ClockSkewWarning);
    }

    [Fact]
    public void A_joined_client_follows_the_sessions_clock_offset_on_every_tick_until_it_closes()
    {
        var clock = new FixedClock(T0);
        var session = new SnapshotRoundTrippingSession(TestSession.StartNew(
            new FakeStore(), clock, new SessionOperator("Müller"), "/x.lagebuch", new[] { ("A?", false) }, Array.Empty<(string, bool)>()))
        {
            HostClockOffset = TimeSpan.FromMinutes(2),
        };
        var ticker = new FakeTicker();
        var vm = new IncidentWorkspaceViewModel(
            session, clock, ticker, Md(), new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController());

        Assert.Equal("Geräteuhr geht 2 min nach", vm.ClockSkewWarning);

        session.HostClockOffset = TimeSpan.FromSeconds(-45);
        ticker.Fire();
        Assert.Equal("Geräteuhr geht 45 s vor", vm.ClockSkewWarning);

        vm.Dispose();
        session.HostClockOffset = TimeSpan.Zero;
        ticker.Fire();
        Assert.Equal("Geräteuhr geht 45 s vor", vm.ClockSkewWarning);
    }

    [Fact]
    public void A_local_incident_never_warns_about_the_clock()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.Equal(TimeSpan.Zero, vm.HostClockOffset);
        Assert.Null(vm.ClockSkewWarning);
    }

    // Full screen hides the rail, so nothing but the map may ever be shown in it.
    [Fact]
    public void The_maps_full_screen_ends_when_another_module_or_tab_is_shown()
    {
        var vm = ClientWorkspace();
        var leadership = vm.NavItems.Single(item => ReferenceEquals(item.Content, vm.LeadershipTabs));
        vm.SelectedNavItem = leadership;
        vm.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.MapTab;
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Lagekarte.ToggleFullScreenCommand.Execute(null);
        Assert.True(vm.IsMapFullScreen);
        Assert.Contains(nameof(vm.IsMapFullScreen), raised);

        vm.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.RolesTab;
        Assert.False(vm.IsMapFullScreen);

        vm.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.MapTab;
        vm.Lagekarte.ToggleFullScreenCommand.Execute(null);
        vm.SelectedNavItem = vm.NavItems.First(item => !ReferenceEquals(item, leadership));
        Assert.False(vm.IsMapFullScreen);
    }

    [Fact]
    public void A_folded_map_panel_stays_folded_when_the_Einsatz_is_continued()
    {
        var vm = ReadOnlyWorkspace(out _);
        var before = vm.Lagekarte;
        before.TogglePanelCommand.Execute(null);

        vm.ContinueEditingCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();

        Assert.NotSame(before, vm.Lagekarte);
        Assert.False(vm.Lagekarte.IsPanelOpen);
        before.IsFullScreen = true; // the replaced map no longer speaks for the workspace
        Assert.False(vm.IsMapFullScreen);
    }

    [Fact]
    public void A_tablets_header_names_the_host_alone() =>
        Assert.Equal("elw-1:5859", ClientWorkspace(remoteHost: "elw-1:5859").ConnectedHost);

    [Fact]
    public void A_joined_client_shows_which_host_it_is_connected_to_until_the_link_drops()
    {
        var vm = ClientWorkspace(remoteHost: "elw-1:5859");

        Assert.Equal("verbunden mit elw-1:5859", vm.ConnectedHostText);
        Assert.True(vm.ShowConnectedHost);

        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.IsConnected = false;

        Assert.False(vm.ShowConnectedHost);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.ShowConnectedHost), raised);
    }

    [Fact]
    public void A_local_incident_shows_no_connected_host()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.Null(vm.ConnectedHostText);
        Assert.False(vm.ShowConnectedHost);
    }

    [Fact]
    public void Close_is_unavailable_on_a_client_workspace()
    {
        var vm = ClientWorkspace();

        Assert.True(vm.IsClient);
        Assert.False(vm.CloseIncidentCommand.CanExecute(null));
    }

    [Fact]
    public void Close_stays_available_on_the_host()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.False(vm.IsClient);
        Assert.True(vm.CloseIncidentCommand.CanExecute(null));
    }

    [Fact]
    public void CanExport_is_true_on_a_client_when_the_platform_can_render_pdfs()
    {
        var vm = ClientWorkspace();

        Assert.True(vm.CanExport);
        Assert.True(vm.ExportPdfCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExportPdf_on_a_client_writes_a_pdf_from_the_synced_state_named_after_the_incidents_start()
    {
        var exportPath = Path.Join(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.pdf");
        var dialogs = new FakeDialogs { ExportPath = exportPath };
        var vm = ClientWorkspace(dialogs);

        vm.ExportPdfCommand.Execute(null);
        await vm.PendingPdfExportOptions!.ExportCommand.ExecuteAsync(null);

        // No .lagebuch on a client, so the name comes from the start time, formatted the way
        // HomeViewModel names a new incident's file.
        Assert.Equal("Einsatz-20260622-0900.pdf", dialogs.LastSuggestedExportName);
        var bytes = await File.ReadAllBytesAsync(exportPath);
        Assert.Equal(0x25, bytes[0]); // %PDF
        Assert.Equal($"PDF exportiert: {Path.GetFileName(exportPath)}", vm.ExportStatus);
        File.Delete(exportPath);
    }

    [Fact]
    public void Header_shows_who_documents_and_offers_the_handover()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.Equal("Müller", vm.OperatorDisplay);
        Assert.True(vm.ChangeOperatorCommand.CanExecute(null));
    }

    [Fact]
    public void A_read_only_workspace_shows_no_operator_and_offers_no_handover()
    {
        var vm = ReadOnlyWorkspace(out _);

        Assert.Null(vm.OperatorDisplay);
        Assert.False(vm.ChangeOperatorCommand.CanExecute(null));
    }

    [Fact]
    public void ChangeOperator_opens_a_handover_prompt_naming_the_current_operator()
    {
        var vm = NewWorkspace(out _, out _);

        vm.ChangeOperatorCommand.Execute(null);

        var prompt = Assert.IsType<OperatorPromptViewModel>(vm.PendingPrompt);
        Assert.True(prompt.IsHandover);
        Assert.Equal("Lagebuchführer wechseln", prompt.Title);
        Assert.Equal("Müller", prompt.PreviousOperatorDisplay);
        Assert.Equal(string.Empty, prompt.OperatorName); // the successor is typed, not edited
    }

    [Fact]
    public void Confirming_the_handover_switches_the_operator_and_logs_it()
    {
        var vm = NewWorkspace(out var store, out _);
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        vm.ChangeOperatorCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.OperatorCallSign = "FFB 12/2";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();

        Assert.Null(vm.PendingPrompt);
        Assert.False(vm.IsReadOnly);
        Assert.Equal("Schmidt (FFB 12/2)", vm.OperatorDisplay);
        Assert.Contains(nameof(IncidentWorkspaceViewModel.OperatorDisplay), changes);
        var entry = Assert.Single(
            store.Load("/x.lagebuch").Incident.Journal,
            e => e.Text == "Lagebuchführerwechsel: Müller → Schmidt (FFB 12/2)");
        Assert.Equal("Schmidt (FFB 12/2)", entry.EnteredBy);
    }

    [Fact]
    public void Cancelling_the_handover_keeps_the_operator()
    {
        var vm = NewWorkspace(out var store, out _);
        var entries = store.Load("/x.lagebuch").Incident.Journal.Count;

        vm.ChangeOperatorCommand.Execute(null);
        vm.CancelPendingPrompt();

        Assert.Null(vm.PendingPrompt);
        Assert.Equal("Müller", vm.OperatorDisplay);
        Assert.Equal(entries, store.Load("/x.lagebuch").Incident.Journal.Count);
    }

    [Fact]
    public void Continue_editing_prompt_is_not_a_handover()
    {
        var vm = ReadOnlyWorkspace(out _);

        vm.ContinueEditingCommand.Execute(null);

        Assert.False(vm.PendingPrompt!.IsHandover);
        Assert.Equal("Wer dokumentiert?", vm.PendingPrompt.Title);
    }

    [Fact]
    public void ContinueEditing_command_disabled_for_closed_incident()
    {
        var vm = ReadOnlyWorkspace(out _, closed: true);
        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CanContinueEditing);
        Assert.False(vm.ContinueEditingCommand.CanExecute(null));
    }

    [Fact]
    public void ContinueEditing_command_enabled_for_open_readonly_incident()
    {
        var vm = ReadOnlyWorkspace(out _);
        Assert.True(vm.IsReadOnly);
        Assert.True(vm.CanContinueEditing);
        Assert.True(vm.ContinueEditingCommand.CanExecute(null));
    }

    [Fact]
    public void ContinueEditing_prompt_offers_the_master_data_call_signs()
    {
        var callSigns = new[] { "FFB 1/40/1", "Aich 42/1" };
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var ro = LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch");
        var vm = new IncidentWorkspaceViewModel(
            ro,
            clock,
            new FakeTicker(),
            MasterDataSet.Empty with { Vehicles = callSigns.Select(c => new Vehicle("FFB Wache 1", c, 9)).ToList() },
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.ContinueEditingCommand.Execute(null);

        Assert.Equal(callSigns, vm.PendingPrompt!.CallSignOptions);
    }

    [Fact]
    public void Confirming_continue_editing_makes_workspace_editable_and_rebuilds_children()
    {
        var vm = ReadOnlyWorkspace(out _);

        vm.ContinueEditingCommand.Execute(null);
        Assert.NotNull(vm.PendingPrompt);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();

        Assert.Null(vm.PendingPrompt);
        Assert.False(vm.IsReadOnly);
        Assert.False(vm.CanContinueEditing);
        Assert.False(vm.Etb.IsReadOnly);
        vm.Etb.NewText = "Meldung";
        Assert.True(vm.Etb.AddEntryCommand.CanExecute(null));
    }

    [Fact]
    public void Cancelling_continue_editing_stays_readonly()
    {
        var vm = ReadOnlyWorkspace(out _);

        vm.ContinueEditingCommand.Execute(null);
        Assert.NotNull(vm.PendingPrompt);
        vm.CancelPendingPrompt();

        Assert.Null(vm.PendingPrompt);
        Assert.True(vm.IsReadOnly);
        Assert.True(vm.CanContinueEditing);
    }

    [Fact]
    public void Continue_editing_then_add_etb_attributes_to_resuming_operator()
    {
        var vm = ReadOnlyWorkspace(out _);

        vm.ContinueEditingCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.OperatorCallSign = "FFB 1";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();

        vm.Etb.NewText = "Lagemeldung";
        vm.Etb.AddEntryCommand.Execute(null);

        Assert.Equal("Schmidt (FFB 1)", vm.Etb.Entries[0].EnteredBy);
    }

    [Fact]
    public void Editable_workspace_has_reminder()
    {
        var vm = NewWorkspace(out _, out _);

        Assert.NotNull(vm.Reminder);
    }

    [Fact]
    public void Closing_workspace_drops_reminder()
    {
        var clock = new FixedClock(T0);
        var store = new FakeStore();
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var ticker = new FakeTicker();
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            ticker,
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null); // confirm the close

        Assert.Null(vm.Reminder);
        Assert.Equal(0, ticker.SubscriberCount); // disposed -> unsubscribed
    }

    [Fact]
    public void ReadOnly_opened_workspace_has_no_reminder()
    {
        var vm = ReadOnlyWorkspace(out _);

        Assert.Null(vm.Reminder);
    }

    // BuildChildren replaces 11 child view models on every lifecycle rebuild (ctor, continue-editing,
    // close, remote read-only flip); each child subscribes to _session.Changed in its own constructor.
    // Before this fix, 7 of them were simply overwritten instead of disposed first, so their old
    // instances stayed subscribed forever — a leak that grows with every rebuild.
    [Fact]
    public void Rebuilding_children_does_not_leak_Changed_subscriptions()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var session = LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch");
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.ContinueEditingCommand.Execute(null); // rebuild #2
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();
        var afterFirstRebuild = ChangedSubscriberCount(session);

        vm.CloseIncidentCommand.Execute(null); // rebuild #3
        vm.PendingConfirm!.ConfirmCommand.Execute(null);
        var afterSecondRebuild = ChangedSubscriberCount(session);

        // One fewer, not equal: closing goes read-only, and a read-only workspace builds no ILS
        // reminder, so the reminder's own subscription (#592) is rightly gone. A leak only adds.
        Assert.Equal(afterFirstRebuild - 1, afterSecondRebuild);
    }

    private static int ChangedSubscriberCount(LocalIncidentSession session)
    {
        var field = typeof(LocalIncidentSession).GetField(
            nameof(LocalIncidentSession.Changed), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var handler = (Delegate?)field!.GetValue(session);
        return handler?.GetInvocationList().Length ?? 0;
    }

    // #279 P1 finding: the workspace itself was never IDisposable, so navigating away only ever
    // disposed children inside BuildChildren (on a rebuild), never on final teardown -- the ticker
    // subscriptions (Scba/Tasks/Reminder) and every child's _session.Changed handler outlived the
    // workspace, ticking and appending to a journal nobody was looking at anymore.
    [Fact]
    public void Dispose_stops_the_ticker_and_unsubscribes_every_child_from_session_changed()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var ticker = new FakeTicker();
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            ticker,
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.Dispose();

        Assert.Equal(0, ticker.SubscriberCount);
        Assert.Equal(0, ChangedSubscriberCount(session));
    }

    [Fact]
    public void Dispose_is_idempotent()
    {
        var vm = NewWorkspace(out _, out _);

        vm.Dispose();
        var exception = Record.Exception(() => vm.Dispose());

        Assert.Null(exception);
    }

    // Every BuildChildren rebuild (ctor, continue-editing, close) already disposes the outgoing
    // children before replacing them (#167 P2) -- Dispose() must only tear down the *current* set
    // once more, not double-dispose every generation that ever existed.
    [Fact]
    public void Dispose_after_rebuilding_children_multiple_times_disposes_only_the_current_set()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var session = LocalIncidentSession.OpenReadOnly(store, clock, "/x.lagebuch");
        var ticker = new FakeTicker();
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            ticker,
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController());

        vm.ContinueEditingCommand.Execute(null); // rebuild #2
        vm.PendingPrompt!.OperatorName = "Schmidt";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmPendingPrompt();

        vm.CloseIncidentCommand.Execute(null); // rebuild #3
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        vm.Dispose();

        Assert.Equal(0, ticker.SubscriberCount);
        Assert.Equal(0, ChangedSubscriberCount(session));

        var exception = Record.Exception(() => vm.Dispose());
        Assert.Null(exception);
    }

    [Fact]
    public void Etb_add_and_create_task_opens_prefilled_task_dialog()
    {
        var vm = NewWorkspace(out _, out _);
        vm.Etb.NewText = "Meldung an ILS";
        vm.Etb.AddEntryAndCreateTaskCommand.Execute(null);

        Assert.NotNull(vm.PendingTaskDialog);
        Assert.Equal("Meldung an ILS", vm.PendingTaskDialog!.Text);
        Assert.Contains(vm.Etb.Entries, e => e.Text == "Meldung an ILS");
    }

    /// <summary>
    /// Reopening the create-task overlay from an already-saved ETB row (#247) -- the one path
    /// #88 left with no way back in once an entry was saved -- must anchor the resulting task's
    /// timer to "now", not that row's own (possibly much older) timestamp, or a stale entry would
    /// spawn a task that is overdue on arrival.
    /// </summary>
    [Fact]
    public void Etb_row_create_task_icon_opens_dialog_anchored_to_now()
    {
        var vm = NewWorkspace(out _, out var clock);
        vm.Etb.NewText = "Lage erkundet";
        vm.Etb.AddEntryCommand.Execute(null);
        var row = Assert.Single(vm.Etb.Entries, e => e.Text == "Lage erkundet");

        clock.Now = clock.Now.AddHours(1); // operator only gets to it later
        var clickTime = clock.Now;
        Assert.True(row.CanCreateTask);
        row.CreateTaskCommand.Execute(null);

        Assert.NotNull(vm.PendingTaskDialog);
        Assert.Equal("Lage erkundet", vm.PendingTaskDialog!.Text);

        vm.PendingTaskDialog!.SaveCommand.Execute(null);

        var task = Assert.Single(vm.Tasks.Rows, t => t.Text == "Lage erkundet");
        Assert.StartsWith(Formatting.Timestamp(clickTime), task.CreatedDisplay, StringComparison.Ordinal);
        Assert.False(task.IsOverdue); // anchored to now, so a fresh 15-minute timer is not overdue
    }

    // --- Persistence failure banner ----------------------------------------------------------
    // IncidentStore's background writer raises SaveFailed on a disk-full/locked/corrupt-DB write
    // (issue #167 P0 #1), but nothing in src/ used to subscribe to it -- the UI kept showing
    // "gespeichert" while nothing reached disk. The workspace now surfaces it as PersistenceError,
    // via the same store the session persists through (passed in here as `store:`).
    private static IncidentWorkspaceViewModel WorkspaceWithStore(IIncidentStore store, out FixedClock clock)
    {
        clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            store,
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        return new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md(),
            new FakeDialogs(),
            new FakeAlarmService(),
            new NoopIncidentHostController(),
            store: store);
    }

    [Fact]
    public void A_failed_background_save_sets_a_German_persistence_error()
    {
        var store = new FakeStore();
        var vm = WorkspaceWithStore(store, out _);

        Assert.Null(vm.PersistenceError);

        store.RaiseSaveFailed(new InvalidOperationException("Datenträger voll"));

        Assert.Equal(
            "Speichern fehlgeschlagen: Datenträger voll — Änderungen werden NICHT gesichert.",
            vm.PersistenceError);
    }

    [Fact]
    public void A_later_successful_save_clears_the_persistence_error()
    {
        var store = new FakeStore();
        var vm = WorkspaceWithStore(store, out _);
        store.RaiseSaveFailed(new InvalidOperationException("Datenträger voll"));
        Assert.NotNull(vm.PersistenceError);

        store.RaiseSaveSucceeded();

        Assert.Null(vm.PersistenceError);
    }

    // Task 3 (a sibling PR) makes the workspace IDisposable; until then LeaveAsync is the one
    // teardown path every caller already goes through (HomeViewModel navigates away via it), so
    // that is where the store subscription comes off -- a closed workspace must not keep the
    // app-lifetime store singleton reacting on its behalf.
    [Fact]
    public async Task Leaving_the_workspace_unsubscribes_from_the_store()
    {
        var store = new FakeStore();
        var vm = WorkspaceWithStore(store, out _);

        await vm.LeaveAsync();
        store.RaiseSaveFailed(new InvalidOperationException("zu spät"));

        Assert.Null(vm.PersistenceError);
    }

    // Review fix round 1: IncidentStore is an app-lifetime singleton and its events carry no
    // incident identity -- unsubscribing before every write queued by THIS workspace has actually
    // landed would either drop a genuine late failure, or (worse) let it surface as the NEXT
    // incident's PersistenceError once someone reuses the store. LeaveAsync must therefore await
    // FlushAsync before unsubscribing. OrderRecordingStore lets this test hold FlushAsync's task
    // pending to observe both halves of that ordering.
    [Fact]
    public async Task LeaveAsync_drains_the_store_before_unsubscribing()
    {
        var store = new OrderRecordingStore();
        var vm = WorkspaceWithStore(store, out _);

        var leaving = vm.LeaveAsync().AsTask();

        // FlushAsync was called, but its task is still pending -- LeaveAsync must not have
        // unsubscribed yet, so a write that was already queued before Leave (and only finishes
        // now, as part of draining) still reaches this workspace's own PersistenceError.
        Assert.Equal(new[] { "FlushAsync" }, store.Calls);
        store.RaiseSaveFailed(new InvalidOperationException("Datenträger voll"));
        Assert.Equal(
            "Speichern fehlgeschlagen: Datenträger voll — Änderungen werden NICHT gesichert.",
            vm.PersistenceError);

        store.CompleteFlush();
        await leaving;

        // Unsubscribed only now: an event belonging to whatever incident reuses this app-lifetime
        // store next must not bleed into this already-left, dead workspace.
        vm.PersistenceError = null;
        store.RaiseSaveFailed(new InvalidOperationException("gehört zum nächsten Einsatz"));
        Assert.Null(vm.PersistenceError);
    }

    // --- #422: the Atemschutz header bars lead to the Atemschutz tab --------------------------

    /// <summary>Puts one Trupp under air, which is what makes the header's Druckabfrage bar live.</summary>
    private static void StartATrupp(IncidentWorkspaceViewModel vm)
    {
        vm.Scba.NewDesignation = "Angriffstrupp";
        vm.Scba.NewTruppfuehrer = "Müller";
        vm.Scba.NewTruppmann = "Schmidt";
        vm.Scba.AddTruppCommand.Execute(null);
        vm.Scba.Trupps[^1].StartCommand.Execute(null);
    }

    private static WorkspaceNavItemViewModel? NavItemFor(IncidentWorkspaceViewModel vm, object content) =>
        vm.NavItems.FirstOrDefault(i => ReferenceEquals(i.Content, content));

    [Fact]
    public void Showing_a_trupp_moves_the_rail_to_the_atemschutz_tab()
    {
        var vm = EditableWorkspace(new FakeHostController());
        StartATrupp(vm);
        vm.SelectedNavItem = NavItemFor(vm, vm.EtbTabs);

        vm.Scba.ShowMostUrgentControlCommand.Execute(null);

        Assert.Same(NavItemFor(vm, vm.Scba), vm.SelectedNavItem);
        Assert.Same(vm.Scba.Trupps[0], vm.Scba.SelectedTrupp);
    }

    [Fact]
    public void A_rebuilt_workspace_stops_listening_to_the_atemschutz_view_model_it_replaced()
    {
        var vm = EditableWorkspace(new FakeHostController());
        StartATrupp(vm);
        var replaced = vm.Scba;

        // Closing the Einsatz rebuilds every child; the outgoing Atemschutz view model must not
        // keep steering the rail of the workspace that outlived it.
        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);
        Assert.NotSame(replaced, vm.Scba);

        var etb = NavItemFor(vm, vm.EtbTabs);
        vm.SelectedNavItem = etb;
        replaced.ShowMostUrgentControlCommand.Execute(null);

        Assert.Same(etb, vm.SelectedNavItem);
    }

    [Fact]
    public void Showing_a_trupp_leaves_the_rail_alone_when_atemschutz_is_switched_off()
    {
        // A brigade can hide the module in the Stammdaten Navigation list. The header bars are
        // driven by the Atemschutz view model rather than by the rail, so they still appear —
        // there is simply no tab to send the operator to.
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            Md() with { Navigation = new[] { new NavEntry(NavModules.Scba, null, false) } },
            new FakeDialogs(),
            new FakeAlarmService(),
            new FakeHostController());
        StartATrupp(vm);
        var etb = NavItemFor(vm, vm.EtbTabs);
        vm.SelectedNavItem = etb;

        vm.Scba.ShowMostUrgentControlCommand.Execute(null);

        Assert.Null(NavItemFor(vm, vm.Scba));
        Assert.Same(etb, vm.SelectedNavItem);

        // The Trupp is still selected, so switching the module back on lands on the right row.
        Assert.Same(vm.Scba.Trupps[0], vm.Scba.SelectedTrupp);
    }

    // --- Focus stays where the user left it (#542) ---------------------------------------------
    [Fact]
    public void Rebuilding_after_close_keeps_the_selected_module()
    {
        var vm = EditableWorkspace(new FakeHostController());
        vm.SelectedNavItem = NavItemFor(vm, vm.Scba);

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.Same(NavItemFor(vm, vm.Scba), vm.SelectedNavItem);
        Assert.True(vm.SelectedNavItem!.IsSelected);
    }

    [Fact]
    public void Rebuilding_after_close_keeps_the_selected_checklist()
    {
        var vm = NewWorkspace(out _, out _);
        var checklist = vm.NavItems.First(i => i.IsChecklist);
        vm.SelectedNavItem = checklist;

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.NotSame(checklist, vm.SelectedNavItem);
        Assert.True(vm.SelectedNavItem!.IsChecklist);
        Assert.Equal(checklist.Header, vm.SelectedNavItem.Header);
    }

    // --- Führung: the board, Funktionen and Kräfte as tabs of one rail entry -------------------
    [Fact]
    public void Fuehrung_is_one_rail_entry_holding_the_board_funktionen_and_kraefte()
    {
        var vm = EditableWorkspace(new FakeHostController());

        var fuehrung = Assert.Single(vm.NavItems, i => i.ModuleKey == NavModules.Leadership);
        Assert.Same(vm.LeadershipTabs, fuehrung.Content);
        Assert.Equal("FÜHRUNG", fuehrung.Header);
        Assert.Same(vm.Leadership, vm.LeadershipTabs.Board);
        Assert.Same(vm.Roles, vm.LeadershipTabs.Roles);
        Assert.Same(vm.Forces, vm.LeadershipTabs.Forces);
        Assert.Null(NavItemFor(vm, vm.Roles));
        Assert.Null(NavItemFor(vm, vm.Forces));
        Assert.Null(NavItemFor(vm, vm.Leadership));
    }

    [Fact]
    public void Fuehrung_opens_on_the_kraefte_tab()
    {
        var vm = EditableWorkspace(new FakeHostController());

        Assert.Equal(LeadershipTabsViewModel.ForcesTab, vm.LeadershipTabs.SelectedTabIndex);
    }

    [Theory]
    [InlineData(LeadershipTabsViewModel.ForcesTab, LeadershipTabsViewModel.ForcesTab)]
    [InlineData(LeadershipTabsViewModel.OrganisationTab, LeadershipTabsViewModel.OrganisationTab)]
    [InlineData(LeadershipTabsViewModel.MapTab, LeadershipTabsViewModel.MapTab)]
    [InlineData(LeadershipTabsViewModel.ForcesTab - 1, LeadershipTabsViewModel.ForcesTab)]
    [InlineData(LeadershipTabsViewModel.MapTab + 1, LeadershipTabsViewModel.ForcesTab)]
    public void A_fuehrung_tab_index_from_outside_the_four_tabs_opens_kraefte(int requested, int expected)
    {
        var vm = EditableWorkspace(new FakeHostController());

        var tabs = new LeadershipTabsViewModel(vm.Leadership, vm.Roles, vm.Forces, vm.Lagekarte, requested);

        Assert.Equal(expected, tabs.SelectedTabIndex);
    }

    [Fact]
    public void Opening_the_KARTE_tab_picks_up_a_pack_downloaded_while_the_Einsatz_is_open()
    {
        var library = new FakeRegionPackLibrary();
        var session = TestSession.StartNew(new FakeStore(), new FixedClock(T0), new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(session, new FixedClock(T0), new FakeTicker(), Md(), new FakeDialogs(), new FakeAlarmService(), new FakeHostController(), mapPacks: library);
        Assert.True(vm.Lagekarte.HasNoMap);

        library.Preinstall(FakeRegionPackLibrary.Pack("sta", "Landkreis Starnberg"));
        vm.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.MapTab;

        Assert.False(vm.Lagekarte.HasNoMap);
        Assert.True(vm.Lagekarte.CanSearchAddresses);
    }

    // A read-only flip synced from another device rebuilds every module; the Lagebuchführer must
    // not be thrown back from the board to Kräfte by something done elsewhere.
    [Fact]
    public void Rebuilding_after_close_keeps_the_open_fuehrung_tab()
    {
        var vm = EditableWorkspace(new FakeHostController());
        vm.SelectedNavItem = NavItemFor(vm, vm.LeadershipTabs);
        vm.LeadershipTabs.SelectedTabIndex = LeadershipTabsViewModel.OrganisationTab;
        var replaced = vm.LeadershipTabs;

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.NotSame(replaced, vm.LeadershipTabs);
        Assert.Same(NavItemFor(vm, vm.LeadershipTabs), vm.SelectedNavItem);
        Assert.Equal(LeadershipTabsViewModel.OrganisationTab, vm.LeadershipTabs.SelectedTabIndex);
    }

    [Fact]
    public void A_phone_layout_reaches_every_fuehrung_tab()
    {
        var vm = EditableWorkspace(new FakeHostController());

        vm.IsNarrow = true;

        Assert.True(vm.LeadershipTabs.IsNarrow);
        Assert.True(vm.Leadership.IsNarrow);
        Assert.True(vm.Roles.IsNarrow);
        Assert.True(vm.Forces.IsNarrow);
    }

    [Fact]
    public void Showing_a_trupp_asks_the_view_for_focus()
    {
        var vm = EditableWorkspace(new FakeHostController());
        StartATrupp(vm);
        var requests = 0;
        vm.ModuleFocusRequested += (_, _) => requests++;

        vm.Scba.ShowMostUrgentControlCommand.Execute(null);

        Assert.Equal(1, requests);
    }

    [Fact]
    public void Selecting_a_rail_entry_does_not_ask_for_focus()
    {
        var vm = EditableWorkspace(new FakeHostController());
        var requests = 0;
        vm.ModuleFocusRequested += (_, _) => requests++;

        vm.SelectedNavItem = NavItemFor(vm, vm.Scba);
        vm.SelectNavItemCommand.Execute(NavItemFor(vm, vm.Forces));

        Assert.Equal(0, requests);
    }

    [Fact]
    public void The_narrow_layout_never_asks_for_focus()
    {
        // On a phone, focus pops the soft keyboard over half the module.
        var vm = EditableWorkspace(new FakeHostController());
        vm.IsNarrow = true;
        StartATrupp(vm);
        var requests = 0;
        vm.ModuleFocusRequested += (_, _) => requests++;

        vm.Scba.ShowMostUrgentControlCommand.Execute(null);

        Assert.Same(NavItemFor(vm, vm.Scba), vm.SelectedNavItem);
        Assert.Equal(0, requests);
    }

    // --- Header Meldungen: the quiet strip holds running countdowns only ----------------------
    [Fact]
    public void Countdown_strip_shows_the_running_ils_reminder_and_leaves_when_it_falls_due()
    {
        var clock = new FixedClock(T0);
        var ticker = new FakeTicker();
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session, clock, ticker, Md(), new FakeDialogs(), new FakeAlarmService(), new FakeHostController());
        var raised = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IncidentWorkspaceViewModel.ShowsCountdownStrip))
            {
                raised++;
            }
        };
        Assert.True(vm.ShowsCountdownStrip); // the ILS reminder starts with the incident

        clock.Now = T0.AddHours(1);
        ticker.Fire();

        Assert.True(vm.Reminder!.IsDue);
        Assert.False(vm.ShowsCountdownStrip);
        Assert.True(raised > 0);
    }

    // --- #415: an ETB entry to the Leitstelle offers the Rückmelde reset -------------------------
    private static (IncidentWorkspaceViewModel Vm, FixedClock Clock) DueReminderWorkspace()
    {
        var clock = new FixedClock(T0);
        var ticker = new FakeTicker();
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session, clock, ticker, Md(), new FakeDialogs(), new FakeAlarmService(), new NoopIncidentHostController());
        clock.Now = T0.AddMinutes(16);
        ticker.Fire();
        return (vm, clock);
    }

    [Fact]
    public void Confirming_the_offer_after_an_etb_entry_to_the_ils_resets_the_reminder_without_a_second_entry()
    {
        var (vm, _) = DueReminderWorkspace();
        var reminder = Assert.IsType<ReminderViewModel>(vm.Reminder);
        Assert.True(reminder.IsDue);

        vm.Etb.NewText = "Lagemeldung: Feuer aus";
        vm.Etb.NewTo = "ILS";
        vm.Etb.AddEntryCommand.Execute(null);

        var confirm = Assert.IsType<ConfirmDialogViewModel>(vm.PendingConfirm);
        confirm.ConfirmCommand.Execute(null);

        Assert.False(reminder.IsDue);
        Assert.Null(vm.PendingConfirm);
        Assert.DoesNotContain(vm.Etb.Entries, e => e.Text.StartsWith("Rückmeldung an", StringComparison.Ordinal));
        Assert.Single(vm.Etb.Entries, e => e.Text == "Lagemeldung: Feuer aus");
    }

    [Fact]
    public void Cancelling_the_offer_leaves_the_reminder_due()
    {
        var (vm, _) = DueReminderWorkspace();

        vm.Etb.NewText = "Nachforderung RTW";
        vm.Etb.NewTo = "ILS";
        vm.Etb.AddEntryCommand.Execute(null);
        Assert.IsType<ConfirmDialogViewModel>(vm.PendingConfirm).CancelCommand.Execute(null);

        Assert.True(Assert.IsType<ReminderViewModel>(vm.Reminder).IsDue);
        Assert.Null(vm.PendingConfirm);
    }

    [Fact]
    public void An_etb_entry_to_someone_else_asks_nothing()
    {
        var (vm, _) = DueReminderWorkspace();

        vm.Etb.NewText = "Lagemeldung";
        vm.Etb.NewTo = "EL";
        vm.Etb.AddEntryCommand.Execute(null);

        Assert.Null(vm.PendingConfirm);
    }

    [Fact]
    public void Countdown_strip_stays_off_in_a_read_only_workspace()
    {
        var vm = EditableWorkspace(new FakeHostController());

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.Null(vm.Reminder);
        Assert.False(vm.ShowsCountdownStrip);
    }

    // --- #460: the Aufgabe-fällig bar leads to the Aufgaben tab -------------------------------

    /// <summary>A workspace holding one task whose five-minute timer ran out a minute ago.</summary>
    private static IncidentWorkspaceViewModel WorkspaceWithAnOverdueTask(MasterDataSet masterData)
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            new[] { ("A?", false) },
            Array.Empty<(string, bool)>());
        var vm = new IncidentWorkspaceViewModel(
            session,
            clock,
            new FakeTicker(),
            masterData,
            new FakeDialogs(),
            new FakeAlarmService(),
            new FakeHostController());
        vm.Tasks.NewText = "Wasserversorgung prüfen";
        vm.Tasks.NewTimerMinutes = 5;
        vm.Tasks.AddTaskCommand.Execute(null);
        clock.Now = T0.AddMinutes(6);
        return vm;
    }

    [Fact]
    public void Showing_a_task_moves_the_rail_to_the_aufgaben_tab()
    {
        var vm = WorkspaceWithAnOverdueTask(Md());
        vm.SelectedNavItem = NavItemFor(vm, vm.EtbTabs);

        vm.Tasks.ShowMostOverdueTaskCommand.Execute(null);

        Assert.Same(NavItemFor(vm, vm.Tasks), vm.SelectedNavItem);
        Assert.Equal("Wasserversorgung prüfen", vm.Tasks.SelectedTask?.Text);
    }

    [Fact]
    public void A_rebuilt_workspace_stops_listening_to_the_tasks_view_model_it_replaced()
    {
        var vm = WorkspaceWithAnOverdueTask(Md());
        var replaced = vm.Tasks;

        vm.CloseIncidentCommand.Execute(null);
        vm.PendingConfirm!.ConfirmCommand.Execute(null);
        Assert.NotSame(replaced, vm.Tasks);

        var etb = NavItemFor(vm, vm.EtbTabs);
        vm.SelectedNavItem = etb;
        replaced.ShowMostOverdueTaskCommand.Execute(null);

        Assert.Same(etb, vm.SelectedNavItem);
    }

    [Fact]
    public void Showing_a_task_leaves_the_rail_alone_when_aufgaben_is_switched_off()
    {
        var vm = WorkspaceWithAnOverdueTask(
            Md() with { Navigation = new[] { new NavEntry(NavModules.Tasks, null, false) } });
        var etb = NavItemFor(vm, vm.EtbTabs);
        vm.SelectedNavItem = etb;

        vm.Tasks.ShowMostOverdueTaskCommand.Execute(null);

        Assert.Null(NavItemFor(vm, vm.Tasks));
        Assert.Same(etb, vm.SelectedNavItem);
    }
}

// Controls exactly when FlushAsync's task completes, and records call order, so
// LeaveAsync_drains_the_store_before_unsubscribing can prove LeaveAsync drains the queue (and any
// event a still-in-flight write raises) before it unsubscribes.
internal sealed class OrderRecordingStore : IIncidentStore
{
    private readonly TaskCompletionSource _flushGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<string> Calls { get; } = new();

    public void Save(string path, Incident incident)
    {
    }

    public Task FlushAsync(CancellationToken cancellationToken = default)
    {
        Calls.Add("FlushAsync");
        return _flushGate.Task;
    }

    public void CompleteFlush() => _flushGate.TrySetResult();

    public Task<string> KeepDamagedCopyAsync(string path) => throw new NotSupportedException();

    public LoadedIncident Load(string path) => throw new NotSupportedException();

    public IncidentState? TryReadState(string path) => null;

    public Task SaveFileBytesAsync(string path, string storageFileName, byte[] bytes, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SaveFileStreamAsync(string path, string storageFileName, Stream source, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<byte[]?> TryReadFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.FromResult<byte[]?>(null);

    public Task DeleteFileBytesAsync(string path, string storageFileName, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public event Action<Exception>? SaveFailed;

    public event Action? SaveSucceeded;

    public void RaiseSaveFailed(Exception ex) => SaveFailed?.Invoke(ex);

    public void RaiseSaveSucceeded() => SaveSucceeded?.Invoke();
}

// Simulates a generation failure (e.g. disk full) so ExportPdf's try/catch can be exercised
// without relying on an actual I/O failure.
internal sealed class ThrowingPdfExporter : IIncidentPdfExporter
{
    public bool CanExport => true;

    public byte[] Generate(Incident incident, DateTimeOffset asOf, IReadOnlyDictionary<Guid, byte[]> fileBytes, IReadOnlyDictionary<Guid, string> pdfAttachmentPaths, IncidentPdfSections sections = IncidentPdfSections.All) =>
        throw new InvalidOperationException("Datenträger voll");
}

internal sealed class FakeLastPdfExportStore : ILastPdfExportStore
{
    private LastPdfExport? _seed;

    public FakeLastPdfExportStore(LastPdfExport? seed = null) => _seed = seed;

    public string? SetPath { get; private set; }

    public DateTimeOffset? SetAt { get; private set; }

    public LastPdfExport? GetLastExport() => _seed;

    public void SetLastExport(string path, DateTimeOffset exportedAt)
    {
        SetPath = path;
        SetAt = exportedAt;
        _seed = new LastPdfExport(path, exportedAt);
    }
}

internal sealed class FakeDialogs : IFileDialogService
{
    public string? ExportPath { get; set; }

    public string? AttachmentPath { get; set; }

    public string? LastOpenedPath { get; private set; }

    public string? LastOpenedUrl { get; private set; }

    public string? LastMailAddress { get; private set; }

    public string? LastPhoneNumber { get; private set; }

    public string? LastSuggestedExportName { get; private set; }

    public string? LastSuggestedSaveName { get; private set; }

    /// <summary>What <see cref="PickSaveAsync"/> answers; null stands in for a cancelled picker.</summary>
    public string? SavePath { get; set; } = "/x.lagebuch";

    /// <summary>What <see cref="PickFolderAsync"/> answers; null stands in for a cancelled picker.</summary>
    public string? FolderPath { get; set; }

    public Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null)
    {
        LastSuggestedSaveName = suggestedFileName;
        return Task.FromResult(SavePath);
    }

    public Task<string?> PickFolderAsync(string? initialFolder = null) => Task.FromResult(FolderPath);

    /// <summary>What <see cref="PickAlarmFileAsync"/> answers; null stands in for a cancelled picker.</summary>
    public string? AlarmFilePath { get; set; }

    public Task<string?> PickAlarmFileAsync() => Task.FromResult(AlarmFilePath);

    public Task<string?> PickOpenAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportPdfAsync(string suggestedFileName)
    {
        LastSuggestedExportName = suggestedFileName;
        return Task.FromResult(ExportPath);
    }

    public Task<string?> PickImportJsonAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportJsonAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickAttachmentAsync() => Task.FromResult(AttachmentPath);

    /// <summary>Set to make <see cref="OpenFileAsync"/> fail, standing in for a launcher that throws.</summary>
    public Exception? OpenFileFailure { get; set; }

    public Task OpenFileAsync(string path)
    {
        LastOpenedPath = path;
        return OpenFileFailure is null ? Task.CompletedTask : Task.FromException(OpenFileFailure);
    }

    public Task OpenUrlAsync(string url)
    {
        LastOpenedUrl = url;
        return Task.CompletedTask;
    }

    public Task OpenMailAsync(string address)
    {
        LastMailAddress = address;
        return Task.CompletedTask;
    }

    public Task OpenPhoneAsync(string number)
    {
        LastPhoneNumber = number;
        return Task.CompletedTask;
    }

    /// <summary>False, like the desktop; set to stand in for Android's share sheet.</summary>
    public bool CanShareFiles { get; set; }

    public string? SharedPath { get; private set; }

    public string? SharedMimeType { get; private set; }

    /// <summary>Set to make <see cref="ShareFileAsync"/> fail, standing in for a share sheet that throws.</summary>
    public Exception? ShareFailure { get; set; }

    public Task ShareFileAsync(string path, string mimeType)
    {
        SharedPath = path;
        SharedMimeType = mimeType;
        return ShareFailure is null ? Task.CompletedTask : Task.FromException(ShareFailure);
    }
}

// Hostable controller double: unlike NoopIncidentHostController (CanHost=false, which hides the
// toggle) this reports CanHost=true so ToggleSharing runs. Optionally fails StartAsync to exercise
// the bind-failure path (e.g. port already in use).
internal sealed class FakeHostController : IIncidentHostController
{
    private readonly Exception? _failWith;

    public FakeHostController(string shareHint = "Erreichbar unter https://192.168.0.5:5859", Exception? failWith = null)
    {
        ShareHint = shareHint;
        _failWith = failWith;
    }

    public bool CanHost => true;

    public bool IsHosting { get; private set; }

    public string? ShareHint { get; }

    public string? SharePin { get; private set; }

    public string? ShareKennung { get; private set; }

    public bool StartCalled { get; private set; }

    /// <summary>The Stammdaten the workspace handed over when sharing started (#183).</summary>
    public MasterDataSet? LastMasterData { get; private set; }

    public Task StartAsync(LocalIncidentSession session, MasterDataSet masterData, CancellationToken cancellationToken = default)
    {
        StartCalled = true;
        LastMasterData = masterData;
        if (_failWith is not null)
        {
            throw _failWith;
        }

        IsHosting = true;
        SharePin = "1234";
        ShareKennung = "7K2Q-M9XD-4HPA";
        return Task.CompletedTask;
    }

    public bool StopCalled { get; private set; }

    public bool JoinsClosed { get; private set; }

    public event EventHandler? JoinsClosedChanged;

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        StopCalled = true;
        IsHosting = false;
        SharePin = null;
        JoinsClosed = false;
        ShareKennung = null;
        return Task.CompletedTask;
    }

    /// <summary>Stands in for the host spending its PIN budget (#288).</summary>
    public void CloseJoins()
    {
        JoinsClosed = true;
        JoinsClosedChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RenewPin()
    {
        SharePin = "5678";
        JoinsClosed = false;
        JoinsClosedChanged?.Invoke(this, EventArgs.Empty);
    }
}
