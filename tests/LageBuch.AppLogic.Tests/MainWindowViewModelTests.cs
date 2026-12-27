using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Etb;
using LageBuch.Persistence.MasterData;
using LageBuch.Sync;

namespace LageBuch.AppLogic.Tests;

public class MainWindowViewModelTests
{
    // FixedClock here (from IncidentSessionTests.cs) requires an explicit timestamp — the original
    // parameterless new FixedClock() does not compile against it.
    private static readonly DateTimeOffset T0 = new(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));

    // A trust store is required here (not just cosmetic): CancelJoin_aborts_a_stuck_connection_attempt
    // below drives a real RemoteIncidentSession.ConnectAsync against a loopback listener, and
    // ConnectAsync has no accept-any fallback -- it needs a real ITrustStore to even attempt the TLS
    // handshake it's cancelling. A fresh temp-backed JsonTrustStore per HomeViewModel keeps every
    // test's TOFU state isolated from the others.
    private static MainWindowViewModel New(IFileDialogService? dialogs = null, ILastConnectionStore? lastConnection = null)
    {
        var trustStore = new JsonTrustStore(Path.Join(Path.GetTempPath(), $"trust-{Guid.NewGuid():N}.json"));
        var home = new HomeViewModel(new FakeStore(), new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), new FixedClock(T0), new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0", trustStore: trustStore, lastConnection: lastConnection);
        return new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), dialogs ?? new FakeDialogs(), "0.1.0");
    }

    [Fact]
    public void F1_opens_the_shortcut_overview_from_any_view_and_its_close_removes_it()
    {
        var vm = New();

        Assert.True(vm.TryRunShortcut(new KeyChord(ShortcutKey.F1)));
        Assert.NotNull(vm.PendingShortcutOverview);
        Assert.Equal(new ShortcutOverviewViewModel().Rows, vm.PendingShortcutOverview!.Rows);

        vm.PendingShortcutOverview.CloseCommand.Execute(null);
        Assert.Null(vm.PendingShortcutOverview);
    }

    [Fact]
    public void No_shortcut_runs_while_a_shell_overlay_is_open()
    {
        var vm = New();
        vm.ShowAboutCommand.Execute(null);

        Assert.False(vm.TryRunShortcut(new KeyChord(ShortcutKey.F1)));
        Assert.Null(vm.PendingShortcutOverview);
    }

    [Fact]
    public void A_module_shortcut_without_an_open_einsatz_does_nothing()
    {
        var vm = New();

        Assert.False(vm.TryRunShortcut(new KeyChord(ShortcutKey.D1, Ctrl: true)));
    }

    [Fact]
    public void Starts_on_home()
    {
        var vm = New();
        Assert.IsType<HomeViewModel>(vm.CurrentView);
        Assert.Null(vm.PendingPrompt);
    }

    [Fact]
    public void RequestNewIncident_shows_operator_prompt()
    {
        // Only who documents is asked here; the Stichwort (and every other head datum) is entered
        // afterwards through the workspace's Einsatzdaten dialog.
        var vm = New();
        vm.RequestNewIncidentCommand.Execute(null);
        Assert.NotNull(vm.PendingPrompt);
        Assert.False(vm.PendingPrompt!.CollectsHost);
    }

    [Fact]
    public void RequestNewIncident_prompt_offers_the_master_data_call_signs()
    {
        var vm = New();
        vm.RequestNewIncidentCommand.Execute(null);
        Assert.Equal(new[] { "FFB 1/40/1", "Aich 42/1" }, vm.PendingPrompt!.CallSignOptions);
    }

    [Fact]
    public void Confirming_operator_for_new_navigates_to_workspace()
    {
        var vm = New();
        vm.RequestNewIncidentCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Müller";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmOperatorCommand.Execute(null);

        Assert.Null(vm.PendingPrompt);
        Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
    }

    // The Android head keeps the screen on while this is true: the Rückzugsalarm runs on a UI-thread
    // timer, and a device that sleeps mid-Einsatz stops it without a sound.
    [Fact]
    public void An_einsatz_counts_as_open_from_the_workspace_until_the_return_home()
    {
        var vm = New();
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Assert.False(vm.IsIncidentOpen);

        vm.RequestNewIncidentCommand.Execute(null);
        var prompt = Assert.IsType<OperatorPromptViewModel>(vm.PendingPrompt);
        prompt.OperatorName = "Müller";
        prompt.ConfirmCommand.Execute(null);
        vm.ConfirmOperatorCommand.Execute(null);

        Assert.True(vm.IsIncidentOpen);
        Assert.Contains(nameof(MainWindowViewModel.IsIncidentOpen), changes);
    }

    [Fact]
    public async Task Leaving_an_einsatz_for_home_no_longer_counts_it_as_open()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        vm.RequestOpenFileCommand.Execute(null);
        Assert.True(vm.IsIncidentOpen);

        await vm.GoHomeCommand.ExecuteAsync(null);

        Assert.False(vm.IsIncidentOpen);
    }

    [Fact]
    public async Task The_command_bar_makes_way_for_the_map_in_full_screen_and_returns_at_home()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        vm.RequestOpenFileCommand.Execute(null);
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.True(vm.ShowsCommandBar);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        workspace.Lagekarte.ToggleFullScreenCommand.Execute(null);
        Assert.False(vm.ShowsCommandBar);
        Assert.Contains(nameof(vm.ShowsCommandBar), raised);

        raised.Clear();
        await vm.GoHomeCommand.ExecuteAsync(null);
        Assert.True(vm.ShowsCommandBar);
        Assert.Contains(nameof(vm.ShowsCommandBar), raised);
    }

    [Fact]
    public void Back_leaves_full_screen_and_then_does_nothing_in_an_open_Einsatz()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        vm.RequestOpenFileCommand.Execute(null);
        using var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        workspace.Lagekarte.ToggleFullScreenCommand.Execute(null);
        var module = workspace.SelectedNavItem;

        vm.GoBackCommand.Execute(null);
        Assert.False(workspace.IsMapFullScreen);

        vm.GoBackCommand.Execute(null);
        Assert.Same(workspace, vm.CurrentView);
        Assert.Same(module, workspace.SelectedNavItem);
        Assert.Null(workspace.PendingConfirm);
    }

    [Fact]
    public void Back_returns_from_the_Stammdaten_to_the_Startseite_and_stays_there()
    {
        var vm = New();
        vm.ShowMasterDataCommand.Execute(null);
        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);

        vm.GoBackCommand.Execute(null);
        Assert.IsType<HomeViewModel>(vm.CurrentView);

        vm.GoBackCommand.Execute(null);
        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    [Fact]
    public void Cancelling_operator_returns_to_home_without_workspace()
    {
        var vm = New();
        vm.RequestNewIncidentCommand.Execute(null);
        vm.CancelOperatorCommand.Execute(null);
        Assert.Null(vm.PendingPrompt);
        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    // #196: the join dialog's own Cancel button -- not a Home-page banner behind it -- must be able
    // to abort a stuck connect attempt. A bare TCP listener accepts the connection but never drives
    // the socket, hanging the TLS handshake exactly like a host that's reachable but unresponsive.
    //
    // Aborting the attempt must not also close the dialog: a cancelled join and a successful one both
    // leave HomeViewModel.JoinError null, so ConnectToDeviceAsync cannot tell them apart from that
    // alone -- it needs to know the abort was user-requested (via CancelJoinCommand) and keep the
    // prompt (and everything the operator already typed) up for a retry with adjusted Host/PIN.
    [Fact]
    public async Task CancelJoin_aborts_a_stuck_connection_attempt_without_closing_the_dialog()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;

        var vm = New();
        vm.RequestJoinDeviceCommand.Execute(null);
        vm.PendingPrompt!.Host = $"127.0.0.1:{port}";
        vm.PendingPrompt.Pin = "0000";
        vm.PendingPrompt.ConfirmCommand.Execute(null);

        var confirming = vm.ConnectToDeviceCommand.ExecuteAsync(null);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (vm.PendingPrompt is { IsBusy: false } && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.True(vm.PendingPrompt!.IsBusy);

        vm.CancelJoinCommand.Execute(null);
        await confirming;

        var prompt = vm.PendingPrompt;
        Assert.NotNull(prompt); // dialog stays up -- only the connection attempt was aborted
        Assert.False(prompt!.IsBusy);
        Assert.Null(prompt.ErrorMessage); // a user-initiated cancel is not a failure
        Assert.Equal($"127.0.0.1:{port}", prompt.Host); // fields survive for an immediate retry
        Assert.Equal("0000", prompt.Pin);
        Assert.True(prompt.IsHostStage);
        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    [Fact]
    public void Join_prompt_prefills_the_host_and_pin_of_the_last_connection()
    {
        var vm = New(lastConnection: new FakeLastConnectionStore { Saved = new LastConnection("elw-1", null, T0, "5393") });

        vm.RequestJoinDeviceCommand.Execute(null);

        Assert.Equal("elw-1", vm.PendingPrompt?.Host);
        Assert.Equal("5393", vm.PendingPrompt?.Pin);
    }

    [Fact]
    public void Join_prompt_starts_empty_without_a_last_connection()
    {
        var vm = New(lastConnection: new FakeLastConnectionStore());

        vm.RequestJoinDeviceCommand.Execute(null);

        Assert.Equal(string.Empty, vm.PendingPrompt?.Host);
        Assert.Equal(string.Empty, vm.PendingPrompt?.Pin);
    }

    [Fact]
    public void RequestOpenFile_opens_readonly_without_prompt()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");

        vm.RequestOpenFileCommand.Execute(null);

        Assert.Null(vm.PendingPrompt); // no operator prompt for open
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.True(workspace.IsReadOnly);
    }

    // Review follow-up to #280: IncidentWorkspaceViewModel subscribes to the app-lifetime
    // IIncidentStore singleton's SaveFailed/SaveSucceeded in its constructor and previously only
    // unsubscribed via its own "ZUR STARTSEITE" -> LeaveAsync path. The top command bar's ÜBERSICHT
    // button reaches GoHomeCommand directly, bypassing that -- without NavigateAwayAsync draining the
    // outgoing workspace first, it would keep reacting to the store forever after being dropped.
    [Fact]
    public async Task GoHome_from_an_open_workspace_unsubscribes_it_from_the_store()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");

        vm.RequestOpenFileCommand.Execute(null);
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);

        await vm.GoHomeCommand.ExecuteAsync(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView);
        store.RaiseSaveFailed(new InvalidOperationException("zu spät"));
        Assert.Null(workspace.PersistenceError); // left workspace must not react to the store anymore
    }

    // Same gap, reached via the top bar's STAMMDATEN button instead of ÜBERSICHT.
    [Fact]
    public async Task ShowMasterData_from_an_open_workspace_unsubscribes_it_from_the_store()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");

        vm.RequestOpenFileCommand.Execute(null);
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);

        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
        store.RaiseSaveFailed(new InvalidOperationException("zu spät"));
        Assert.Null(workspace.PersistenceError);
    }

    // And via ÖFFNEN/NEUER EINSATZ/VERBINDEN: opening a different incident while one is already open,
    // instead of leaving through the current workspace's own affordance first.
    [Fact]
    public async Task Opening_a_second_incident_drains_and_unsubscribes_the_first_workspace_from_the_store()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        TestSession.StartNew(store, clock, new SessionOperator("Schmidt"), "/y.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new OpenPathDialogs("/y.lagebuch"), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");

        await vm.OpenRecent("/x.lagebuch");
        var firstWorkspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);

        await vm.RequestOpenFileCommand.ExecuteAsync(null);
        var secondWorkspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.NotSame(firstWorkspace, secondWorkspace);

        store.RaiseSaveFailed(new InvalidOperationException("veraltet"));
        Assert.Null(firstWorkspace.PersistenceError); // old workspace no longer reacts
        Assert.Equal(
            "Speichern fehlgeschlagen: veraltet — Änderungen werden NICHT gesichert.",
            secondWorkspace.PersistenceError);
    }

    [Fact]
    public async Task OpenRecent_opens_readonly_without_prompt()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");

        await vm.OpenRecent("/x.lagebuch");

        Assert.Null(vm.PendingPrompt);
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.True(workspace.IsReadOnly);
    }

    // #279 P1 finding: neither navigate-home path disposed the outgoing workspace, so its ticker
    // subscriptions (Scba/Tasks/Reminder) and every child's _session.Changed handler outlived the
    // navigation -- an abandoned workspace kept ticking, and a stray session mutation kept reaching
    // view models nobody could see anymore.
    private static (MainWindowViewModel Vm, FakeTicker Ticker) NewWithTicker()
    {
        var ticker = new FakeTicker();
        var home = new HomeViewModel(new FakeStore(), new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), new FixedClock(T0), ticker, new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        return (vm, ticker);
    }

    private static IncidentWorkspaceViewModel OpenNewIncident(MainWindowViewModel vm)
    {
        vm.RequestNewIncidentCommand.Execute(null);
        vm.PendingPrompt!.OperatorName = "Müller";
        vm.PendingPrompt.ConfirmCommand.Execute(null);
        vm.ConfirmOperatorCommand.Execute(null);
        return Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
    }

    // The workspace keeps its session private; reaching in here is what lets these tests raise
    // Changed the same way a remote host broadcast (or another local module) would -- directly on
    // the session, not through a child's own command (which also calls back into the workspace's
    // OnChanged and would render regardless of subscription state, defeating the point of the test).
    private static LocalIncidentSession GetSession(IncidentWorkspaceViewModel workspace)
    {
        var field = typeof(IncidentWorkspaceViewModel).GetField(
            "_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        return (LocalIncidentSession)field!.GetValue(workspace)!;
    }

    [Fact]
    public void GoHome_disposes_the_outgoing_workspace()
    {
        var (vm, ticker) = NewWithTicker();
        var workspace = OpenNewIncident(vm);
        var session = GetSession(workspace);
        var etb = workspace.Etb;
        var entriesBefore = etb.Entries.Count;

        vm.GoHomeCommand.Execute(null);
        workspace.PendingConfirm!.ConfirmCommand.Execute(null); // #463: leaving asks first

        Assert.IsType<HomeViewModel>(vm.CurrentView);
        Assert.Equal(0, ticker.SubscriberCount); // Scba/Tasks/Reminder unsubscribed

        // The workspace is gone, but its children live on until GC -- a session mutation must no
        // longer reach them (Sync() would otherwise render the new entry).
        session.AddJournalEntry(EtbDirection.System, "Nach dem Verlassen erfasst");
        Assert.Equal(entriesBefore, etb.Entries.Count);
    }

    [Fact]
    public void LeaveToHome_from_the_workspace_disposes_it_too()
    {
        var (vm, ticker) = NewWithTicker();
        var workspace = OpenNewIncident(vm);
        var session = GetSession(workspace);
        var etb = workspace.Etb;
        var entriesBefore = etb.Entries.Count;

        // LeaveToHomeCommand is what the workspace's own "leave" affordance invokes -- it raises
        // GoHomeRequested, the same path a joined client's Ended host event drives.
        workspace.LeaveToHomeCommand.Execute(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView);
        Assert.Equal(0, ticker.SubscriberCount);

        session.AddJournalEntry(EtbDirection.System, "Nach dem Verlassen erfasst");
        Assert.Equal(entriesBefore, etb.Entries.Count);
    }

    [Fact]
    public void ShowMasterData_navigates_to_the_editor()
    {
        var vm = New();
        vm.ShowMasterDataCommand.Execute(null);
        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
    }

    [Fact]
    public void Leaving_a_clean_editor_navigates_without_a_prompt()
    {
        var vm = New();
        vm.ShowMasterDataCommand.Execute(null);
        vm.GoHomeCommand.Execute(null);
        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    [Fact]
    public void Leaving_a_dirty_editor_prompts_and_stays_until_confirmed()
    {
        var vm = New();
        vm.ShowMasterDataCommand.Execute(null);
        var editor = Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
        editor.Sections.OfType<EditableListSection>().First().AddCommand.Execute(null); // make dirty

        vm.GoHomeCommand.Execute(null);
        Assert.NotNull(editor.PendingConfirm);
        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView); // still on editor

        editor.PendingConfirm!.ConfirmCommand.Execute(null);
        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    [Fact]
    public void A_second_nav_command_while_the_discard_prompt_is_up_does_not_stack_another()
    {
        var vm = New();
        vm.ShowMasterDataCommand.Execute(null);
        var editor = Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
        editor.Sections.OfType<EditableListSection>().First().AddCommand.Execute(null); // make dirty

        vm.GoHomeCommand.Execute(null);
        var firstPrompt = editor.PendingConfirm;
        Assert.NotNull(firstPrompt);

        vm.RequestOpenFileCommand.Execute(null); // a second nav attempt while the prompt is up

        Assert.Same(firstPrompt, editor.PendingConfirm); // still the same dialog, not a second one
        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView); // navigation did not proceed
    }

    // #463: STAMMDATEN leaves the incident, so it asks first -- a stray tap mid-Einsatz must not
    // throw the Lagebuchführer out of the incident.
    private static MainWindowViewModel NewWithHost(IIncidentHostController host)
    {
        var home = new HomeViewModel(new FakeStore(), new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), new FixedClock(T0), new FakeTicker(), new FakeAlarmService(), host, "1.0.0");
        return new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
    }

    [Fact]
    public async Task Show_master_data_from_an_open_incident_asks_first()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);

        Assert.Same(workspace, vm.CurrentView);
        Assert.Equal("VERLASSEN", workspace.PendingConfirm!.ConfirmLabel); // same prompt as every exit
    }

    [Fact]
    public async Task Confirming_the_prompt_opens_master_data()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);
        workspace.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
    }

    [Fact]
    public async Task Cancelling_the_prompt_keeps_the_incident_open()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);
        workspace.PendingConfirm!.CancelCommand.Execute(null);

        Assert.Same(workspace, vm.CurrentView);
        Assert.Null(workspace.PendingConfirm);
    }

    [Fact]
    public async Task Going_home_from_an_open_incident_asks_first()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.GoHomeCommand.ExecuteAsync(null);
        Assert.Same(workspace, vm.CurrentView);
        Assert.Equal("VERLASSEN", workspace.PendingConfirm!.ConfirmLabel);

        workspace.PendingConfirm.ConfirmCommand.Execute(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView);
    }

    public static TheoryData<string> CommandBarExits => new()
    {
        nameof(MainWindowViewModel.GoHomeCommand),
        nameof(MainWindowViewModel.ShowMasterDataCommand),
        nameof(MainWindowViewModel.RequestOpenFileCommand),
        nameof(MainWindowViewModel.RequestNewIncidentCommand),
        nameof(MainWindowViewModel.RequestJoinDeviceCommand),
    };

    private static IAsyncRelayCommand CommandBarExit(MainWindowViewModel vm, string name) => name switch
    {
        nameof(MainWindowViewModel.GoHomeCommand) => vm.GoHomeCommand,
        nameof(MainWindowViewModel.ShowMasterDataCommand) => vm.ShowMasterDataCommand,
        nameof(MainWindowViewModel.RequestOpenFileCommand) => vm.RequestOpenFileCommand,
        nameof(MainWindowViewModel.RequestNewIncidentCommand) => vm.RequestNewIncidentCommand,
        nameof(MainWindowViewModel.RequestJoinDeviceCommand) => vm.RequestJoinDeviceCommand,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Theory]
    [MemberData(nameof(CommandBarExits))]
    public async Task Every_exit_from_an_open_incident_asks_first(string exit)
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await CommandBarExit(vm, exit).ExecuteAsync(null);

        Assert.Same(workspace, vm.CurrentView);
        Assert.NotNull(workspace.PendingConfirm);
        Assert.Null(vm.PendingPrompt); // neither the operator nor the join prompt is up yet
    }

    [Fact]
    public async Task A_read_only_incident_leaves_without_asking()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        await vm.OpenRecent("/x.lagebuch");
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.True(workspace.IsReadOnly);

        await vm.GoHomeCommand.ExecuteAsync(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView); // nothing to lose, so nothing to confirm
        Assert.Null(workspace.PendingConfirm);
    }

    // NEUER EINSATZ closes whatever Einsatz is loaded, so it asks even for a read-only one.
    [Fact]
    public async Task New_incident_from_a_read_only_incident_asks_first()
    {
        var store = new FakeStore();
        var clock = new FixedClock(T0);
        TestSession.StartNew(store, clock, new SessionOperator("Müller"), "/x.lagebuch", Array.Empty<(string, bool)>(), Array.Empty<(string, bool)>());
        var home = new HomeViewModel(store, new MvFakeMasterData(), new FakeRecent(), new FakeDialogs(), clock, new FakeTicker(), new FakeAlarmService(), new NoopIncidentHostController(), "1.0.0");
        var vm = new MainWindowViewModel(home, new MasterDataEditorViewModel(new MvFakeMasterData(), new FakeDialogs(), new NoFiles()), new FakeDialogs(), "0.1.0");
        await vm.OpenRecent("/x.lagebuch");
        var workspace = Assert.IsType<IncidentWorkspaceViewModel>(vm.CurrentView);
        Assert.True(workspace.IsReadOnly);

        await vm.RequestNewIncidentCommand.ExecuteAsync(null);

        Assert.Same(workspace, vm.CurrentView);
        Assert.Equal("Einsatz verlassen?", workspace.PendingConfirm!.Title);
        Assert.Null(vm.PendingPrompt);
    }

    // The old Einsatz is off the screen before the new one is asked for: a cancelled operator
    // prompt or save picker must not leave the left, unsubscribed workspace showing.
    [Fact]
    public async Task Confirming_new_incident_closes_the_current_one_before_the_prompt()
    {
        var (vm, ticker) = NewWithTicker();
        var workspace = OpenNewIncident(vm);

        await vm.RequestNewIncidentCommand.ExecuteAsync(null);
        workspace.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView);
        Assert.Equal(0, ticker.SubscriberCount); // disposed
        Assert.NotNull(vm.PendingPrompt);
    }

    [Fact]
    public async Task Cancelling_the_leave_prompt_keeps_the_current_incident()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.RequestNewIncidentCommand.ExecuteAsync(null);
        workspace.PendingConfirm!.CancelCommand.Execute(null);

        Assert.Same(workspace, vm.CurrentView);
        Assert.Null(vm.PendingPrompt);
    }

    [Fact]
    public async Task Show_master_data_while_sharing_asks_like_any_exit_and_ends_sharing()
    {
        var host = new FakeHostController();
        var vm = NewWithHost(host);
        var workspace = OpenNewIncident(vm);
        await workspace.ToggleSharingCommand.ExecuteAsync(null);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);
        Assert.Equal("Freigabe beenden?", workspace.PendingConfirm!.Title);
        workspace.PendingConfirm.ConfirmCommand.Execute(null);

        // No Stammdaten lock needed: the editor only opens once the clients are cut off.
        Assert.IsType<MasterDataEditorViewModel>(vm.CurrentView);
        Assert.False(workspace.IsSharing);
        Assert.True(host.StopCalled);
    }

    [Fact]
    public async Task Going_home_while_sharing_asks_first_and_stops_sharing_on_confirm()
    {
        var host = new FakeHostController();
        var vm = NewWithHost(host);
        var workspace = OpenNewIncident(vm);
        await workspace.ToggleSharingCommand.ExecuteAsync(null);

        await vm.GoHomeCommand.ExecuteAsync(null);
        Assert.Same(workspace, vm.CurrentView);
        Assert.False(host.StopCalled);

        workspace.PendingConfirm!.ConfirmCommand.Execute(null);

        Assert.IsType<HomeViewModel>(vm.CurrentView);
        Assert.True(host.StopCalled);
        Assert.False(host.IsHosting);
    }

    [Fact]
    public async Task A_second_navigation_while_the_leave_prompt_is_up_does_not_stack_another()
    {
        var vm = New();
        var workspace = OpenNewIncident(vm);

        await vm.ShowMasterDataCommand.ExecuteAsync(null);
        var firstPrompt = workspace.PendingConfirm;
        await vm.GoHomeCommand.ExecuteAsync(null);

        Assert.Same(firstPrompt, workspace.PendingConfirm);
        Assert.Same(workspace, vm.CurrentView);
    }

    [Fact]
    public void ShowAbout_shows_the_about_overlay_without_touching_navigation()
    {
        var dialogs = new FakeDialogs();
        var vm = New(dialogs);

        vm.ShowAboutCommand.Execute(null);

        var about = Assert.IsType<AboutViewModel>(vm.PendingAbout);
        Assert.Equal("0.1.0", about.Version);
        Assert.Null(vm.PendingPrompt); // no operator prompt involved
        Assert.IsType<HomeViewModel>(vm.CurrentView); // navigation unchanged
    }

    [Fact]
    public async Task The_about_overlay_opens_links_through_the_shared_dialog_service()
    {
        var dialogs = new FakeDialogs();
        var vm = New(dialogs);

        vm.ShowAboutCommand.Execute(null);
        var about = Assert.IsType<AboutViewModel>(vm.PendingAbout);

        await about.OpenRepositoryCommand.ExecuteAsync(null);

        Assert.Equal(about.RepositoryUrl, dialogs.LastOpenedUrl);
    }

    [Fact]
    public void Closing_the_about_overlay_clears_it()
    {
        var vm = New();

        vm.ShowAboutCommand.Execute(null);
        Assert.NotNull(vm.PendingAbout);
        vm.PendingAbout!.CloseCommand.Execute(null);

        Assert.Null(vm.PendingAbout);
    }

    [Fact]
    public void The_easter_egg_closes_About_and_opens_the_game_which_its_close_removes()
    {
        var vm = New();
        vm.ShowAboutCommand.Execute(null);

        for (var i = 0; i < 7; i++)
        {
            vm.PendingAbout!.BadgeTappedCommand.Execute(null);
        }

        Assert.Null(vm.PendingAbout);
        var game = Assert.IsType<FireGameViewModel>(vm.PendingFireGame);
        Assert.IsType<HomeViewModel>(vm.CurrentView);

        game.CloseCommand.Execute(null);
        Assert.Null(vm.PendingFireGame);
    }

    [Fact]
    public void No_shortcut_runs_while_the_game_is_open()
    {
        var vm = New();
        vm.ShowAboutCommand.Execute(null);
        for (var i = 0; i < 7; i++)
        {
            vm.PendingAbout!.BadgeTappedCommand.Execute(null);
        }

        Assert.False(vm.TryRunShortcut(new KeyChord(ShortcutKey.F1)));
        Assert.Null(vm.PendingShortcutOverview);
    }
}

// NoFiles/OpenPathDialogs/MvFakeMasterData are specific to these tests and either don't exist, or
// aren't data-compatible, elsewhere in this project (see Task 5's "Interfaces" note). FakeStore,
// FakeRecent, FakeDialogs, FixedClock, FakeTicker, FakeAlarmService are reused from
// IncidentSessionTests.cs / HomeViewModelTests.cs / IncidentWorkspaceViewModelTests.cs /
// ReminderViewModelTests.cs — all internal and already visible project-wide in this assembly.
internal sealed class NoFiles : IMasterDataFileService
{
    public MasterDataImportResult Read(string path) => new(MasterDataSet.Empty, Array.Empty<string>());

    public void Write(string path, MasterDataSet set)
    {
    }
}

// Distinctly named because HomeViewModelTests.cs's own FakeMasterData doesn't set RadioCallSigns,
// which RequestNewIncident_prompt_offers_the_master_data_call_signs below asserts on.
internal sealed class MvFakeMasterData : IMasterDataProvider
{
    public MasterDataSet Get() => MasterDataSet.Empty with
    {
        Roles = new[] { new Role("EL") },
        ChecklistTemplates = ChecklistTemplate.AufbauAbbau(new[] { new ChecklistTemplateItem("A?", false) }, null),
        TruppTypes = new[] { new TruppType("Angriffstrupp") },
        Vehicles = new[] { new Vehicle("FFB Wache 1", "FFB 1/40/1", 9), new Vehicle("Aich", "Aich 42/1", 6) },
    };

    public void Save(MasterDataSet set)
    {
    }
}

internal sealed class OpenPathDialogs : IFileDialogService
{
    private readonly string _path;

    public OpenPathDialogs(string path = "/x.lagebuch") => _path = path;

    public Task<string?> PickSaveAsync(string suggestedFileName, string? initialFolder = null) => Task.FromResult<string?>(_path);

    public Task<string?> PickOpenAsync() => Task.FromResult<string?>(_path);

    public Task<string?> PickExportPdfAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickImportJsonAsync() => Task.FromResult<string?>(null);

    public Task<string?> PickExportJsonAsync(string suggestedFileName) => Task.FromResult<string?>(null);

    public Task<string?> PickAttachmentAsync() => Task.FromResult<string?>(null);

    public Task OpenFileAsync(string path) => Task.CompletedTask;

    public Task OpenUrlAsync(string url) => Task.CompletedTask;

    public Task OpenMailAsync(string address) => Task.CompletedTask;

    public Task OpenPhoneAsync(string number) => Task.CompletedTask;

    public bool CanShareFiles => false;

    public Task ShareFileAsync(string path, string mimeType) => Task.CompletedTask;
}
