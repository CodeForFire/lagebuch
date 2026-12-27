using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services;
using LageBuch.Sync;

namespace LageBuch.AppLogic.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private enum PendingAction
    {
        None,
        New,

        // A new incident taken up from the alarm the Home screen offers.
        NewFromDispatch,
        Join,
    }

    private readonly HomeViewModel _home;
    private readonly MasterDataEditorViewModel _editor;
    private readonly IFileDialogService _dialogs;
    private readonly string _appVersion;
    private readonly IAlarmService? _alarm;
    private readonly AlarmMute? _alarmMute;
    private readonly ThemeSetting? _theme;
    private readonly IUiDispatcher? _uiDispatcher;
    private PendingAction _pending = PendingAction.None;

    // The alarm offer EINSATZ ANLEGEN accepted, until its operator prompt is answered.
    private DispatchOfferViewModel? _pendingOffer;

    // Set by CancelJoin() and consumed by ConfirmOperatorAsync (#196): a cancelled join leaves
    // HomeViewModel.JoinError null exactly like a successful one, so "JoinError is null" alone can't
    // tell the two apart. This flag is the only way ConfirmOperatorAsync knows the abort was
    // user-requested and must keep the dialog open, rather than closing it as if the join had won.
    private bool _joinCancelledByUser;

    /// <summary>Whether fingers are the pointer here: every control is then at least 48 dp high (#1062).</summary>
    public bool IsTouch { get; init; }

    /// <summary>Whether the device asks for no animations (#1061). The host sets it, and may change it.</summary>
    [ObservableProperty]
    private bool _reduceMotion;

    public MainWindowViewModel(HomeViewModel home, MasterDataEditorViewModel editor, IFileDialogService dialogs, string appVersion, IAlarmService? alarm = null, AlarmMute? alarmMute = null, IUiDispatcher? uiDispatcher = null, ThemeSetting? theme = null)
    {
        _home = home;
        _editor = editor;
        _dialogs = dialogs;
        _appVersion = appVersion;
        _alarm = alarm;
        _alarmMute = alarmMute;
        _theme = theme;
        _uiDispatcher = uiDispatcher;
        _home.WorkspaceOpened = ShowWorkspace;
        _home.ReconnectRequested = () => RequestJoinDeviceCommand.Execute(null);
        if (_home.Dispatch is { } dispatch)
        {
            dispatch.CreateRequested = RequestNewIncidentFromDispatch;
            dispatch.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DispatchInboxViewModel.Offer))
                {
                    OnPropertyChanged(nameof(DispatchNotice));
                }
            };
        }

        _currentView = home;
    }

    // Every opened workspace (local or joined client) routes its "back to Home" here, so a joined
    // client's connection is always torn down on the way out — whether the user left or the host went
    // away (IncidentWorkspaceViewModel.GoHomeRequested). LeaveAsync is a no-op for a local session.
    private void ShowWorkspace(IncidentWorkspaceViewModel ws)
    {
        ws.GoHomeRequested = async () =>
        {
            await ws.LeaveAsync();
            CurrentView = _home;
        };
        CurrentView = ws;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIncidentOpen))]
    [NotifyPropertyChangedFor(nameof(DispatchNotice))]
    private object? _currentView;

    /// <summary>
    /// A quiet line while an Einsatz is on screen and an alarm has come in: it never takes the
    /// screen from the incident being documented. The offer itself waits on the Home screen.
    /// </summary>
    public string? DispatchNotice => IsIncidentOpen && _home.Dispatch?.Offer is { } offer
        ? $"Neuer Alarm: {offer.Title} – auf der Startseite anlegen"
        : null;

    /// <summary>
    /// Whether an Einsatz is on screen. The Android head keeps the display awake while it is: the
    /// Atemschutz countdown and its Rückzugsalarm run on a UI-thread timer, and a tablet that locks
    /// itself mid-Einsatz would stop them without a sound.
    /// </summary>
    public bool IsIncidentOpen => CurrentView is IncidentWorkspaceViewModel;

    /// <summary>
    /// Whether the shell is laid out for a phone. The command bar is a single fixed row of six
    /// actions, which overflows a 411dp viewport by 227px and puts NEUER EINSATZ off the right edge
    /// (CommandBarReachabilityTests); below the breakpoint it keeps one action and folds the rest
    /// into an overflow flyout. The shell's code-behind sets this from the actual width — the
    /// workspace has its own copy, because the two are separate view models.
    /// </summary>
    [ObservableProperty]
    private bool _isNarrow;

    // #304 P0 finding: every navigate-away path funnels through this setter, so disposing the
    // outgoing workspace here (rather than duplicating a Dispose() call at each call site) is what
    // guarantees it happens exactly once, wherever CurrentView moves on to next -- Home via GoHome
    // or GoHomeRequested, the master-data editor, or a freshly opened/joined workspace replacing it.
    // The async remote-session teardown (LeaveAsync) still has to run *before* this fires, since it
    // is what triggers the CurrentView reassignment in the first place (see ShowWorkspace/GoHome).
    partial void OnCurrentViewChanged(object? oldValue, object? newValue)
    {
        if (oldValue is IncidentWorkspaceViewModel outgoing)
        {
            outgoing.PropertyChanged -= OnWorkspaceChanged;
            outgoing.Dispose();
        }

        if (newValue is IncidentWorkspaceViewModel incoming)
        {
            incoming.PropertyChanged += OnWorkspaceChanged;
        }

        OnPropertyChanged(nameof(ShowsCommandBar));
    }

    /// <summary>The command bar makes way while the Lagekarte is in full screen.</summary>
    public bool ShowsCommandBar => CurrentView is not IncidentWorkspaceViewModel { IsMapFullScreen: true };

    private void OnWorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IncidentWorkspaceViewModel.IsMapFullScreen))
        {
            OnPropertyChanged(nameof(ShowsCommandBar));
        }
    }

    [ObservableProperty]
    private OperatorPromptViewModel? _pendingPrompt;

    [ObservableProperty]
    private AboutViewModel? _pendingAbout;

    [ObservableProperty]
    private ShortcutOverviewViewModel? _pendingShortcutOverview;

    [ObservableProperty]
    private FireGameViewModel? _pendingFireGame;

    // Every path that leaves the editor or an open workspace goes through here. Unsaved Stammdaten
    // edits prompt first. Leaving an open, editable incident asks first (#463) -- a stray tap on the
    // command bar mid-Einsatz must not throw the Lagebuchführer out of it; a read-only one has
    // nothing at stake and leaves directly. The workspace owns that prompt, since only it knows
    // whether it is shared or joined. On confirm (or directly), LeaveAsync drains
    // and unsubscribes the workspace from the app-lifetime IIncidentStore singleton (review follow-up
    // to #280) -- otherwise the command bar's ÜBERSICHT/STAMMDATEN/ÖFFNEN/NEUER EINSATZ/VERBINDEN
    // buttons (unlike the workspace's own "ZUR STARTSEITE", which already routes through
    // GoHomeRequested -> LeaveAsync) would drop the old workspace from CurrentView while it stayed
    // subscribed forever. askEvenIfReadOnly makes a read-only incident ask too: NEUER EINSATZ
    // closes whatever is loaded, so it is confirmed whatever the mode.
    private async Task NavigateAwayAsync(Action proceed, bool askEvenIfReadOnly = false)
    {
        if (ReferenceEquals(CurrentView, _editor))
        {
            if (_editor.PendingConfirm is not null)
            {
                return; // a discard prompt is already up — don't stack a second one
            }

            _editor.ConfirmDiscardThen(proceed);
            return;
        }

        if (CurrentView is IncidentWorkspaceViewModel ws)
        {
            if (ws.PendingConfirm is not null)
            {
                return; // a prompt is already up — don't stack a second one
            }

            if (!ws.IsReadOnly || askEvenIfReadOnly)
            {
                // Fire-and-forget like GoHomeRequested: a failed final save surfaces through the
                // store's SaveFailed, not through this task.
                ws.ConfirmLeaveThen(() => _ = LeaveThenAsync(ws, proceed));
                return;
            }

            await ws.LeaveAsync();
        }

        proceed();
    }

    private static async Task LeaveThenAsync(IncidentWorkspaceViewModel ws, Action proceed)
    {
        await ws.LeaveAsync();
        proceed();
    }

    // The old Einsatz goes off the screen (and is disposed) before the new one is asked for, so a
    // cancelled operator prompt or save picker lands on Home rather than on the left workspace.
    [RelayCommand]
    private Task RequestNewIncident() => NavigateAwayAsync(
        () =>
        {
            CurrentView = _home;
            _pending = PendingAction.New;
            PendingPrompt = new OperatorPromptViewModel(callSignOptions: _home.CallSignOptions, personnel: _home.Personnel);
        },
        askEvenIfReadOnly: true);

    // EINSATZ ANLEGEN on the Home screen's alarm: the same operator prompt as a new incident. The
    // offer is kept as it was accepted, since a scan meanwhile may drop or replace it; its ticks are
    // read only once the Lagebuchführer is confirmed, so the ones set meanwhile count.
    private void RequestNewIncidentFromDispatch()
    {
        _pending = PendingAction.NewFromDispatch;
        _pendingOffer = _home.Dispatch?.Offer;
        PendingPrompt = new OperatorPromptViewModel(callSignOptions: _home.CallSignOptions, personnel: _home.Personnel);
    }

    // Opening is read-only and prompt-free; the workspace handles upgrading to editable.
    [RelayCommand]
    private Task RequestOpenFile() => NavigateAwayAsync(() => _home.OpenFileCommand.Execute(null));

    // Joining another device's hosted incident (§6), in two stages of one prompt (#459): host and
    // PIN first (ConnectToDevice -> HomeViewModel.ReachDeviceAsync), then who documents on this
    // device, suggested from the host's Stammdaten (ConfirmOperator -> HomeViewModel.JoinDeviceAsync).
    // No suggestions up front: this device's own roster is not the one the join will work with.
    [RelayCommand]
    private Task RequestJoinDevice() => NavigateAwayAsync(() =>
    {
        _pending = PendingAction.Join;
        PendingPrompt = new OperatorPromptViewModel(collectHost: true)
        {
            // The host address rarely changes once set up (a station's ELW, a fixed
            // LAN address) -- prefill last time's so the operator doesn't retype it every join.
            Host = _home.LastConnection?.Host ?? string.Empty,

            // The PIN too, valid for as long as the host keeps sharing: reconnecting mid-Einsatz
            // must not mean asking around for it. A stale one is rejected once and then cleared.
            Pin = _home.LastConnection?.Pin ?? string.Empty,
        };
    });

    [RelayCommand]
    private Task ShowMasterData() => NavigateAwayAsync(() => CurrentView = _editor);

    // The join prompt's first stage (#459): reach the host, then ask for the operator from its
    // Stammdaten -- or report why not, in the same prompt, keeping what was typed (#182).
    [RelayCommand]
    private async Task ConnectToDeviceAsync()
    {
        if (PendingPrompt is not { IsHostStage: true } prompt)
        {
            return;
        }

        prompt.IsBusy = true;
        await _home.ReachDeviceCommand.ExecuteAsync(new DeviceRequest(prompt.Host, prompt.Pin));
        prompt.IsBusy = false;

        if (_joinCancelledByUser)
        {
            // #196: only the attempt is dead, not the dialog -- stay put so Host/PIN can be adjusted.
            _joinCancelledByUser = false;
            return;
        }

        if (!ReferenceEquals(prompt, PendingPrompt))
        {
            // The prompt went away while the host was being reached; nobody is left to ask.
            await _home.DiscardPendingJoinAsync();
            return;
        }

        if (_home.PendingJoinIncident is { } incident && _home.PendingJoinMasterData is { } masterData)
        {
            prompt.ShowOperatorStage(incident, masterData);
        }
        else
        {
            ReportJoinErrorTo(prompt);
        }
    }

    // Ownership of the message moves to the dialog so the Home banner underneath doesn't also show
    // it; _home's cert-changed host tracking is deliberately left alone, since ResetTrust() still
    // needs it.
    private void ReportJoinErrorTo(OperatorPromptViewModel prompt)
    {
        if (_home.JoinError is { } error)
        {
            prompt.ReportJoinFailure(error, _home.CanResetTrustedCertificate);
            _home.JoinError = null;
        }
    }

    [RelayCommand]
    private async Task ConfirmOperatorAsync()
    {
        var prompt = PendingPrompt;
        var op = prompt?.Result;
        var action = _pending;
        if (op is null)
        {
            return;
        }

        if (action is PendingAction.New or PendingAction.NewFromDispatch)
        {
            PendingPrompt = null;
            _pending = PendingAction.None;
            var dispatch = _pendingOffer?.ToImport(); // set only by EINSATZ ANLEGEN
            _pendingOffer = null;
            _home.NewIncidentCommand.Execute(new NewIncidentRequest(op, dispatch));
            return;
        }

        // Join, second stage (#459): the host is reached, this completes it for the operator just
        // chosen. Keep the dialog up across the attempt instead of closing it up front (#182). On
        // failure the connection is spent, so the error goes back into the same prompt, which
        // returns to host and PIN with everything else still as typed.
        prompt!.IsBusy = true;
        await _home.JoinDeviceCommand.ExecuteAsync(op);
        prompt.IsBusy = false;

        if (_joinCancelledByUser)
        {
            // #196: the operator aborted the connection attempt itself (CancelJoin) — only that
            // attempt is dead, not the dialog. The reached connection went with it, so back to
            // host and PIN, with every field exactly as typed, to retry immediately.
            _joinCancelledByUser = false;
            prompt.ReportJoinFailure("Verbindung abgebrochen.", certificateChanged: false);
            return;
        }

        if (_home.JoinError is null)
        {
            PendingPrompt = null;
            _pending = PendingAction.None;
        }
        else
        {
            ReportJoinErrorTo(prompt);
        }
    }

    // #182: lets the operator reset TOFU trust for the host without leaving the join dialog, then
    // clears the dialog's own error state so they can retype the PIN and retry immediately.
    [RelayCommand]
    private void ResetTrust()
    {
        _home.ResetTrustedCertificateCommand.Execute(null);
        if (PendingPrompt is { } prompt)
        {
            prompt.ErrorMessage = null;
            prompt.CertificateChanged = false;
        }
    }

    [RelayCommand]
    private async Task CancelOperatorAsync()
    {
        PendingPrompt = null;
        _pending = PendingAction.None;
        _pendingOffer = null;
        CurrentView = _home;

        // A join dialog closed after its host was reached: release that connection (#459).
        await _home.DiscardPendingJoinAsync();
    }

    // #196: the join dialog's own Cancel button raises this (instead of CancelOperator) while a
    // connection attempt is in flight. It only aborts the attempt — the dialog stays up (see the
    // _joinCancelledByUser checks in ConnectToDeviceAsync and ConfirmOperatorAsync, which are what
    // actually keep it open once the already-awaited command unwinds from the cancellation).
    [RelayCommand]
    private void CancelJoin()
    {
        if (_home.ReachDeviceCommand.IsRunning)
        {
            _joinCancelledByUser = true;
            _home.ReachDeviceCancelCommand.Execute(null);
        }
        else if (_home.JoinDeviceCommand.IsRunning)
        {
            _joinCancelledByUser = true;
            _home.JoinDeviceCancelCommand.Execute(null);
        }
    }

    [RelayCommand]
    private Task GoHome() => NavigateAwayAsync(() => CurrentView = _home);

    /// <summary>
    /// Android's Back key, once no dialog is left to cancel. It leaves the Lagekarte's full screen and
    /// the Stammdaten. In an open Einsatz and on the Startseite it does nothing on purpose: a stray
    /// press must neither change the view nor stop the Atemschutz countdown.
    /// </summary>
    [RelayCommand]
    private void GoBack()
    {
        if (CurrentView is IncidentWorkspaceViewModel { IsMapFullScreen: true } workspace)
        {
            workspace.Lagekarte.IsFullScreen = false;
        }
        else if (ReferenceEquals(CurrentView, _editor))
        {
            GoHomeCommand.Execute(null);
        }
    }

    // The About overlay sits on top of whatever view is current and navigates nowhere, so it is
    // deliberately not routed through NavigateAwayAsync — no discard prompt should block it.
    [RelayCommand]
    private void ShowAbout()
    {
        var about = new AboutViewModel(_dialogs, _appVersion, _alarm, _alarmMute, theme: _theme);
        about.Closed += (_, _) => PendingAbout = null;
        about.EasterEggRequested += (_, _) => ShowFireGame();
        PendingAbout = about;
    }

    // The easter egg replaces the About card rather than stacking on it, so Esc leaves the game
    // straight back to wherever the Lagebuchführer was.
    private void ShowFireGame()
    {
        PendingAbout = null;
        var game = new FireGameViewModel(TimeProvider.System, Random.Shared, _uiDispatcher);
        game.Closed += (_, _) => PendingFireGame = null;
        PendingFireGame = game;
    }

    // Like About: an overlay over whatever is current, navigating nowhere (#544).
    [RelayCommand]
    private void ShowShortcutOverview()
    {
        var overview = new ShortcutOverviewViewModel();
        overview.Closed += (_, _) => PendingShortcutOverview = null;
        PendingShortcutOverview = overview;
    }

    /// <summary>
    /// Runs a global shortcut (#544); false when it does not apply, so the key goes on to the
    /// focused control. No shortcut runs while an overlay is open, the overview's own included:
    /// the overlay owns the keyboard until Esc closes it. F1 works on every view; everything else
    /// is the open Einsatz's.
    /// </summary>
    public bool TryRunShortcut(KeyChord chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (PendingPrompt is not null || PendingAbout is not null || PendingShortcutOverview is not null
            || PendingFireGame is not null || _editor.PendingConfirm is not null || ShortcutRegistry.Find(chord) is not { } shortcut)
        {
            return false;
        }

        if (shortcut.Action == ShortcutAction.ShowOverview)
        {
            ShowShortcutOverview();
            return true;
        }

        return CurrentView is IncidentWorkspaceViewModel ws && ws.TryRunShortcut(chord);
    }

    public Task OpenRecent(string path) => NavigateAwayAsync(() => _home.OpenRecentCommand.Execute(path));
}
