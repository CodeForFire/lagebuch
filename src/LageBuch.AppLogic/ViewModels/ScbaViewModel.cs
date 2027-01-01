using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Time;
using LageBuch.Persistence.MasterData;

using LageBuch.Sync;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>
/// One row of the Atemschutzüberwachung table. A Trupp moves through three states —
/// waiting (registered, not under air), active (clock running), returned. Live values
/// (elapsed/remaining/alarm/next-control) are recomputed on each ticker tick via <see cref="Refresh"/>.
/// Per-row actions are supplied as callbacks by the owning <see cref="ScbaViewModel"/> so XAML binds
/// simple parameterless commands.
/// </summary>
public sealed partial class ScbaTruppRow : ObservableObject
{
    /// <summary>The Ort field's length limit, for the view.</summary>
    public const int MaxLocationLength = AtemschutzTrupp.MaxLocationLength;

    private readonly IClock _clock;
    private readonly bool _isReadOnly;
    private readonly Action _onStart;
    private readonly Action<int, string?> _onRecordPressure;
    private readonly Action _onWithdraw;
    private readonly Action _onMarkRemoved;
    private readonly Action<Guid?> _onAssignSafetyTrupp;

    // Re-pointed by Update rather than replaced with a whole new row (#294) -- see Update's remarks.
    private AtemschutzTrupp _trupp;

    // The Trupps this one stands by for as Sicherheitstrupp, joined for display; null when it
    // stands by for nobody (#834).
    private string? _coveredTrupps;

    public ScbaTruppRow(
        AtemschutzTrupp trupp,
        IClock clock,
        bool isReadOnly,
        Action onStart,
        Action<int, string?> onRecordPressure,
        Action onWithdraw,
        Action onMarkRemoved,
        IReadOnlyList<SafetyTruppChoice> safetyTruppChoices,
        string? safetyTruppHint,
        string? coveredTrupps,
        IReadOnlyList<TruppTypeChoice> truppTypeChoices,
        Action<Guid?> onAssignSafetyTrupp)
    {
        ArgumentNullException.ThrowIfNull(trupp);
        _trupp = trupp;
        _clock = clock;
        _isReadOnly = isReadOnly;
        _onStart = onStart;
        _onRecordPressure = onRecordPressure;
        _onWithdraw = onWithdraw;
        _onMarkRemoved = onMarkRemoved;
        _onAssignSafetyTrupp = onAssignSafetyTrupp;
        SafetyTruppChoices = safetyTruppChoices;
        SafetyTruppHint = safetyTruppHint;
        _coveredTrupps = coveredTrupps;
        TruppTypeChoices = truppTypeChoices;
    }

    public Guid Id => _trupp.Id;

    public int TruppNumber => _trupp.TruppNumber;

    public string Designation => _trupp.Designation;

    public string DisplayName => _trupp.DisplayName;

    public string Members => _trupp.MembersDisplay;

    /// <summary>
    /// The crew one name per line. Roster names are "Lastname, Firstname", so two of them joined
    /// on a single line overflow the column and a CSA crew of three has no chance — the grid
    /// clips rather than wraps, which silently hides who is under air.
    /// </summary>
    public IReadOnlyList<string> MemberLines =>
        _trupp.Members.Select(m => m.Name).ToArray();

    /// <summary>The crew with their positions, for the row tooltip.</summary>
    public string MembersDetail =>
        string.Join("\n", _trupp.Members.Select(m => $"{m.RoleDisplay}: {m.Name}"));

    public string? CallSign => _trupp.CallSign;

    public bool IsWaiting => _trupp.IsWaiting;

    public bool IsActive => _trupp.IsActive;

    public bool IsWithdrawing => _trupp.IsWithdrawing;

    public bool IsReturned => _trupp.IsReturned;

    public bool IsAlarm => _trupp.IsAlarm(_clock.Now);

    public bool IsControlDue => _trupp.IsControlDue(_clock.Now);

    public string StartTimeDisplay => _trupp.StartTime is { } s ? Formatting.TimeOfDay(s) : "—";

    public string? PressureDisplay => _trupp.LatestPressure is { } p ? $"{p} bar" : null;

    /// <summary>Where the Trupp last said it was at a Druckabfrage, or "—".</summary>
    public string LocationDisplay => _trupp.LatestLocation ?? "—";

    public string ElapsedDisplay =>
        _trupp.StartTime is { } start && !UnreadableTime.IsUnreadable(start)
        && !(_trupp.ExitTime is { } exit && UnreadableTime.IsUnreadable(exit))
            ? Clock(_trupp.Elapsed(_clock.Now))
            : "—";

    public string RemainingDisplay
    {
        get
        {
            if (!(_trupp.IsActive || _trupp.IsWithdrawing))
            {
                return "—";
            }

            var remaining = _trupp.Remaining(_clock.Now);
            return remaining <= TimeSpan.Zero ? "überzogen" : Clock(remaining);
        }
    }

    public string ControlRemainingDisplay
    {
        get
        {
            if (!(_trupp.IsActive || _trupp.IsWithdrawing))
            {
                return "—";
            }

            var remaining = _trupp.ControlRemaining(_clock.Now);
            return remaining <= TimeSpan.Zero ? "fällig" : Clock(remaining);
        }
    }

    public string StatusDisplay => _trupp.StatusLabel(_clock.Now);

    /// <summary>The Trupps that may be designated as this one's Sicherheitstrupp, "— kein —"
    /// first. Carried on the row rather than the ViewModel because the flyout's item template binds
    /// against the entry itself, the same shape ForceRow uses for its status options.</summary>
    public IReadOnlyList<SafetyTruppChoice> SafetyTruppChoices { get; private set; }

    /// <summary>The flyout button's face: the Sicherheitstrupp in force, or "— kein —". A crew
    /// standing by as Sicherheitstrupp shows whom it covers instead, which is also why its picker
    /// is disabled (#834).</summary>
    public string SafetyTruppButtonText =>
        _coveredTrupps is not null
            ? $"sichert {_coveredTrupps}"
            : SafetyTruppChoices.FirstOrDefault(c => c.Id == _trupp.SafetyTruppId)?.Display
                ?? SafetyTruppChoice.NoneDisplay;

    /// <summary>The single amber line under the picker, or null when there is nothing to say.
    /// Recomputed by the ViewModel on every incident change and pushed in through
    /// <see cref="Update"/>.</summary>
    public string? SafetyTruppHint { get; private set; }

    public bool HasSafetyTruppHint => !string.IsNullOrEmpty(SafetyTruppHint);

    public bool CanAssignSafetyTrupp => !_isReadOnly && !_trupp.IsReturned && _coveredTrupps is null;

    /// <summary>Today's Trupp-Arten for the row's Trupp-Art flyout (#835), plus the Trupp's own
    /// when the Stammdaten no longer list it. Carried on the row for the reason
    /// <see cref="SafetyTruppChoices"/> is.</summary>
    public IReadOnlyList<TruppTypeChoice> TruppTypeChoices { get; private set; }

    /// <summary>An abgenommen Trupp's record is complete, so its Trupp-Art is no longer changed.</summary>
    public bool CanChangeTruppType => !_isReadOnly && !_trupp.IsReturned;

    /// <summary>
    /// The Druck being typed for the next Druckkontrolle; null while the field is empty. It starts
    /// empty and is emptied after every recording (#539): pre-filled with the last reading, one
    /// reflex Enter recorded that old value as a new one.
    /// </summary>
    [ObservableProperty]
    private int? _pressureInput;

    /// <summary>Where the Trupp says it is, typed beside the Druck; optional, and emptied with it.</summary>
    [ObservableProperty]
    private string? _locationInput;

    /// <summary>The last Ort as the empty field's placeholder, the way <see cref="PressurePlaceholder"/>
    /// shows the last Druck: in sight, but not recorded again unless it is typed.</summary>
    public string LocationPlaceholder =>
        _trupp.LatestLocation is { } l ? $"zuletzt {l}" : "Ort";

    /// <summary>The last reading as the empty field's placeholder, so the operator sees what the
    /// Trupp reported last without it being one keypress away from being recorded again.</summary>
    public string PressurePlaceholder =>
        _trupp.LatestPressure is { } p ? $"zuletzt {p}" : "bar";

    /// <summary>Set by a press that could not record anything; null otherwise (#412).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPressureError))]
    private string? _pressureError;

    public bool HasPressureError => PressureError is not null;

    /// <summary>
    /// Set by the first press of a Druck that is valid but not believable (#539), which records
    /// nothing. Pressing again with the same value records it: a leaking cylinder really does lose
    /// air that fast, and must never be refused.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPressureWarning))]
    private string? _pressureWarning;

    public bool HasPressureWarning => PressureWarning is not null;

    // The value the operator has already been warned about; a second press of it is the confirmation.
    private int? _warnedPressure;

    partial void OnPressureInputChanged(int? value)
    {
        // Any edit is a new attempt: what was said about the previous value no longer applies.
        PressureError = null;
        PressureWarning = null;
        _warnedPressure = null;
    }

    // Only the error: a warning is about the Druck, and still stands whatever the Ort says.
    partial void OnLocationInputChanged(string? value) => PressureError = null;

    private bool CanStart => !_isReadOnly && _trupp.IsWaiting;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => _onStart();

    private bool CanRecordPressure => !_isReadOnly && (_trupp.IsActive || _trupp.IsWithdrawing);

    /// <summary>
    /// DRUCK, and Enter in the field (#539). Only the read-only rule and the Trupp's state gate it;
    /// a value that cannot be recorded says so and stays in the field, the way every form does
    /// since #437.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRecordPressure))]
    private void RecordPressure()
    {
        if (PressureInput is not { } bar || bar < 0 || bar > AtemschutzTrupp.MaxPressureBar)
        {
            PressureError = ValidationMessages.ControlPressure;
            return;
        }

        var location = string.IsNullOrWhiteSpace(LocationInput) ? null : LocationInput.Trim();
        if (location is { Length: > AtemschutzTrupp.MaxLocationLength })
        {
            PressureError = ValidationMessages.ControlLocationTooLong;
            return;
        }

        if (bar != _warnedPressure && !_trupp.IsPlausiblePressure(bar, _clock.Now))
        {
            _warnedPressure = bar;
            PressureWarning = $"⚠ Ungewöhnlicher Druck (zuletzt {_trupp.LatestPressure} bar) – erneut bestätigen";
            return;
        }

        _onRecordPressure(bar, location);
        PressureInput = null; // only once it is recorded: a failed write must not take the value with it
        LocationInput = null;
    }

    private bool CanWithdraw => !_isReadOnly && _trupp.IsActive;

    [RelayCommand(CanExecute = nameof(CanWithdraw))]
    private void Withdraw() => _onWithdraw();

    private bool CanMarkRemoved => !_isReadOnly && _trupp.IsWithdrawing;

    [RelayCommand(CanExecute = nameof(CanMarkRemoved))]
    private void MarkRemoved() => _onMarkRemoved();

    /// <summary>
    /// Re-points this row at the current state of its Trupp, instead of the ViewModel replacing the
    /// row object on every change. Replacing it is what <see cref="ScbaViewModel.RefreshTrupps"/>
    /// used to do (#294), and no row holding an interactive control survives being torn down while
    /// the operator is using it.
    /// </summary>
    /// <remarks>
    /// <paramref name="trupp"/> may be a different instance than the one held: a joined device
    /// rebuilds its whole aggregate from each snapshot. <see cref="PressureInput"/> and
    /// <see cref="LocationInput"/> are deliberately left alone — they are a half-typed Druckabfrage,
    /// and another device's edit must not overwrite what the operator is in the middle of entering.
    /// </remarks>
    public void Update(
        AtemschutzTrupp trupp,
        IReadOnlyList<SafetyTruppChoice> safetyTruppChoices,
        string? safetyTruppHint,
        string? coveredTrupps,
        IReadOnlyList<TruppTypeChoice> truppTypeChoices)
    {
        ArgumentNullException.ThrowIfNull(trupp);
        ArgumentNullException.ThrowIfNull(safetyTruppChoices);
        ArgumentNullException.ThrowIfNull(truppTypeChoices);
        _trupp = trupp;
        SafetyTruppChoices = safetyTruppChoices;
        SafetyTruppHint = safetyTruppHint;
        _coveredTrupps = coveredTrupps;
        TruppTypeChoices = truppTypeChoices;

        // Replacing the list outright is safe here, unlike with the ComboBox this replaced: a
        // flyout has no selection model holding indices into it, and its entries are only realised
        // while it is open.
        OnPropertyChanged(nameof(SafetyTruppChoices));
        OnPropertyChanged(nameof(SafetyTruppButtonText));
        OnPropertyChanged(nameof(SafetyTruppHint));
        OnPropertyChanged(nameof(HasSafetyTruppHint));

        // The Trupp-Art can change underneath the row (#835), and with it the name.
        OnPropertyChanged(nameof(TruppTypeChoices));
        OnPropertyChanged(nameof(Designation));
        OnPropertyChanged(nameof(DisplayName));
        Refresh();
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(IsWithdrawing));
        OnPropertyChanged(nameof(IsReturned));
        OnPropertyChanged(nameof(IsAlarm));
        OnPropertyChanged(nameof(IsControlDue));
        OnPropertyChanged(nameof(StartTimeDisplay));
        OnPropertyChanged(nameof(PressureDisplay));
        OnPropertyChanged(nameof(PressurePlaceholder));
        OnPropertyChanged(nameof(LocationDisplay));
        OnPropertyChanged(nameof(LocationPlaceholder));
        OnPropertyChanged(nameof(ElapsedDisplay));
        OnPropertyChanged(nameof(RemainingDisplay));
        OnPropertyChanged(nameof(ControlRemainingDisplay));
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(CanAssignSafetyTrupp));
        OnPropertyChanged(nameof(CanChangeTruppType));
        StartCommand.NotifyCanExecuteChanged();
        RecordPressureCommand.NotifyCanExecuteChanged();
        WithdrawCommand.NotifyCanExecuteChanged();
        MarkRemovedCommand.NotifyCanExecuteChanged();
    }

    private static string Clock(TimeSpan span) => $"{(int)span.TotalMinutes:00}:{span.Seconds:00}";
}

public sealed partial class ScbaViewModel : ObservableObject, INarrowAware, IEntryForm, IDisposable
{
    private readonly IIncidentSession _session;
    private readonly IClock _clock;
    private readonly IAlarmService _alarm;
    private readonly Action _onChanged;
    private readonly IDisposable? _subscription;
    private readonly HashSet<Guid> _alarmLogged = new();

    // Druckabfrage due-crossings that have already sounded. Unlike _alarmLogged (a one-way state
    // that only ever grows until the Trupp returns), control-due toggles on and off every Abfrage-
    // Intervall, so an id is removed once no longer due, letting the next crossing sound again.
    private readonly HashSet<Guid> _controlDueAnnounced = new();

    // Bereitstellen presses whose answer never came (#995 review), each logged once a Stand shows
    // its Trupp. A list: the form stays open after one, so a second crew can be lost the same way.
    private readonly List<ScbaSubmission> _unanswered = new();

    // Rückzugsalarm speaks instead of sounding a looping siren (#81), repeating on this cadence
    // while unacknowledged so it stays insistent -- mirrors ReminderViewModel's ILS cue exactly,
    // just at 15s instead of 60s given the life-safety stakes. Reset to null by AcknowledgeAlarm
    // (so the next cycle announces immediately) and by a newly-tripped alarm (so a second Trupp
    // alarming after an ack is heard right away rather than waiting out the window).
    private static readonly TimeSpan RetreatRepeatInterval = TimeSpan.FromSeconds(15);

    // True once the user has hand-edited the Einsatzzeit; after that a Trupp-type switch must not
    // overwrite it. Programmatic sets (default application, form reset) are fenced by _applyingDefault
    // so they do not count as a user edit.
    private readonly IncidentSettings _settings;

    /// <summary>
    /// The Trupp-Typen as the Stammdaten describe them -- crew size and Einsatzzeit included.
    /// <see cref="TruppTypeOptions"/> is only their names, for the picker; this is what the form
    /// reads the rules from since #398 took them off the hard-coded designations.
    /// </summary>
    private readonly IReadOnlyList<TruppType> _truppTypes;
    private DateTimeOffset? _lastAlarmAnnouncedAt;

    private bool _maxDurationUserEdited;

    // A number typed for a numbered Trupp-Art (#995) survives a Trupp registered elsewhere; only
    // the suggestion moves on.
    private bool _typeNumberUserEdited;

    // Same idea for the Abfrage-Intervall, which otherwise defaults to a third of the Einsatzzeit
    // (#78) -- a hand-typed interval must survive a later Einsatzzeit change.
    private bool _controlIntervalUserEdited;

    private bool _applyingDefault;

    private bool _registering;

    public ScbaViewModel(IIncidentSession session, MasterDataSet masterData, IClock clock, ITicker ticker, IAlarmService alarm, Action onChanged)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(masterData);
        ArgumentNullException.ThrowIfNull(ticker);
        _session = session;
        _clock = clock;
        _alarm = alarm;
        _onChanged = onChanged;
        _settings = masterData.Settings;

        // Seed the add-Trupp form defaults. Direct field writes so no OnChanged fires and the
        // fields do not read as user-edited. No Trupp-Typ is selected yet, so the Einsatzzeit is
        // the same fallback an unlisted type gets -- "nothing selected" and "type the Stammdaten
        // do not describe" must read identically, or the number would depend on how you got here.
        _newMaxDurationMinutes = AtemschutzTrupp.DefaultMaxDurationMinutes;
        _newReturnPressureBar = _settings.ReturnPressureBar;
        _newEntryPressure = 300;
        _newTruppNumber = session.Incident.NextFreeScbaTruppNumber();
        _newTypeNumber = 1;
        IsReadOnly = session.IsReadOnly;
        _truppTypes = masterData.TruppTypes;
        TruppTypeOptions = masterData.TruppTypes.Select(t => t.Name).ToArray();
        CallSignOptions = CallSignsOfForces(session.Incident);
        PersonOptions = masterData.Personnel.Select(p => p.DisplayName).ToArray();
        Trupps = new ObservableCollection<ScbaTruppRow>(session.Incident.ScbaTrupps.Select(CreateRow));
        _session.Changed += RefreshTrupps;

        // The property setter path (below) is what marks an interval as user-edited, so the
        // initial derivation from _newMaxDurationMinutes must go through it once here too.
        ApplyDefaultControlInterval();

        // Suppress re-logging alarms for trupps already alarming when the incident is reopened.
        foreach (var t in session.Incident.ScbaTrupps)
        {
            if ((t.IsActive || t.IsWithdrawing) && t.IsAlarm(_clock.Now))
            {
                _alarmLogged.Add(t.Id);
            }
        }

        // A closed incident is historical: no live ticking, no auto-logging (it cannot mutate).
        _subscription = IsReadOnly ? null : ticker.Subscribe(OnTick);
    }

    public bool IsReadOnly { get; }

    public IReadOnlyList<string> TruppTypeOptions { get; }

    /// <summary>Largest Einsatzzeit this form's spinner offers. Shared with the Stammdaten editor's
    /// so a Trupp-Typ can always be registered at the Einsatzzeit its own row specifies.</summary>
    public static int MaxDurationLimitMinutes => AtemschutzTrupp.MaxEditableDurationMinutes;

    /// <summary>
    /// Funkrufname suggestions: the Kräfte entered for this Einsatz, whatever their Status, rather
    /// than every vehicle in the Stammdaten -- a Trupp rides with a unit that is here. Still only
    /// suggestions: the box stays free text for an ad-hoc or mutual-aid call sign (#92).
    /// </summary>
    public IReadOnlyList<string> CallSignOptions { get; private set; }

    /// <summary>
    /// Name suggestions for the crew boxes. Empty when no personnel roster is installed, which is
    /// the normal state on a fresh clone — the boxes stay free text either way.
    /// </summary>
    public IReadOnlyList<string> PersonOptions { get; }

    public ObservableCollection<ScbaTruppRow> Trupps { get; }

    /// <summary>
    /// The row the Trupp table has selected, and the row a jump from the header bars lands on
    /// (#422). Survives an incident-wide change because <see cref="RefreshTrupps"/> reconciles the
    /// rows in place rather than replacing them (#294).
    /// </summary>
    [ObservableProperty]
    private ScbaTruppRow? _selectedTrupp;

    // Quiet until the first press: a tab that opens already scolding teaches nothing.
    private bool _errorsShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewDesignationError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    [NotifyPropertyChangedFor(nameof(NewZweiterTruppmannError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    [NotifyPropertyChangedFor(nameof(RequiresThirdMember))]
    [NotifyPropertyChangedFor(nameof(IsNamedByNumber))]
    [NotifyPropertyChangedFor(nameof(NewTypeNumberError))]
    [NotifyPropertyChangedFor(nameof(NewDuplicateTruppError))]
    private string _newDesignation = string.Empty;

    /// <summary>
    /// Whether the selected Trupp-Typ is called by a number rather than a Funkrufname (#995), per
    /// its Stammdaten row. The form then shows NUMMER in place of FUNKRUFNAME and the Trupp is
    /// registered as "CSA-Trupp 1". An unlisted designation is named by Funkrufname, as ever.
    /// </summary>
    public bool IsNamedByNumber =>
        StammdatenCatalogue.Find(NewDesignation, _truppTypes)?.NamedByNumber == true;

    /// <summary>
    /// The number a numbered Trupp-Typ's Trupp is called by: suggested as the next one free for
    /// that Trupp-Art in this Einsatz, and the Lagebuchführer's to overwrite (#995). Unlike
    /// <see cref="NewTruppNumber"/> this is user-edited, so a taken number is refused with a
    /// message rather than ever reaching the domain. Null is an emptied box: the NumericUpDown
    /// writes null, which an int would drop, leaving the old number to register unseen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewTypeNumberError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int? _newTypeNumber;

    partial void OnNewTypeNumberChanged(int? value)
    {
        if (!_applyingDefault)
        {
            _typeNumberUserEdited = true;
        }
    }

    // Asked only for a numbered Trupp-Art: the TRUPP-ART ComboBox writes null into NewDesignation
    // when its selection is cleared on reset, despite the property's type, and the query must
    // never see that.
    private void ApplyDefaultTypeNumber()
    {
        var previous = _applyingDefault;
        _applyingDefault = true;
        NewTypeNumber = IsNamedByNumber ? _session.Incident.NextFreeTypeNumber(NewDesignation) : 1;
        _applyingDefault = previous;
    }

    /// <summary>
    /// Whether the selected Trupp-Typ is crewed by three, according to the Stammdaten. Drives the
    /// visibility of the third name box and, through <c>CanAddTrupp</c>, whether the form may be
    /// submitted at all -- which is where the per-type crew rule is enforced now that the domain
    /// only checks what it can prove without the Stammdaten it cannot see (#398).
    /// <para>
    /// A designation the Stammdaten do not list is an ordinary two-person Trupp. An Einsatz in
    /// progress must never be blocked by a missing Stammdaten row.
    /// </para>
    /// </summary>
    public bool RequiresThirdMember =>
        StammdatenCatalogue.Find(NewDesignation, _truppTypes)?.MemberCount >= AtemschutzTrupp.MaxMemberCount;

    /// <summary>
    /// Truppführer. A Trupp always has one; the crew is never a single free-text field.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewTruppfuehrerError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string _newTruppfuehrer = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewTruppmannError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string _newTruppmann = string.Empty;

    /// <summary>Only used -- and only required -- for a Trupp-Typ crewed by three.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewZweiterTruppmannError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string _newZweiterTruppmann = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewDuplicateTruppError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string? _newCallSign;

    /// <summary>
    /// Internally assigned, never user-edited (#217): a hand-typed duplicate crashed
    /// <see cref="Domain.Incident.AddScbaTrupp"/>, so only the constructor,
    /// <see cref="AddTruppAsync"/>, and <see cref="RefreshTrupps"/> ever set it. The registration
    /// dock does not show it at all (#416) -- a read-only TextBox still took focus and a tab
    /// stop while ignoring every keystroke. The number first becomes visible on the registered
    /// Trupp, through <see cref="Domain.Atemschutz.AtemschutzTrupp.FormatDisplayName"/>.
    /// </summary>
    [ObservableProperty]
    private int _newTruppNumber;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewEntryPressureError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int _newEntryPressure;

    [ObservableProperty]
    private int _newMaxDurationMinutes;

    [ObservableProperty]
    private int _newReturnPressureBar;

    [ObservableProperty]
    private int _newControlIntervalMinutes;

    partial void OnNewMaxDurationMinutesChanged(int value)
    {
        if (!_applyingDefault)
        {
            _maxDurationUserEdited = true;
        }

        // The Abfrage-Intervall tracks the Einsatzzeit (a third of it) unless separately overridden,
        // whether this change came from the user or from ApplyDefaultMaxDuration below.
        if (!_controlIntervalUserEdited)
        {
            ApplyDefaultControlInterval();
        }
    }

    partial void OnNewControlIntervalMinutesChanged(int value)
    {
        if (!_applyingDefault)
        {
            _controlIntervalUserEdited = true;
        }
    }

    // Switching the Trupp-Typ re-suggests the Einsatzzeit its Stammdaten row carries, but only
    // while the user has not overridden the field — a hand-typed value survives.
    partial void OnNewDesignationChanged(string value)
    {
        if (!_maxDurationUserEdited)
        {
            ApplyDefaultMaxDuration();
        }

        // Another Trupp-Art counts its own numbers, so a number typed for the previous one means
        // nothing for this one.
        _typeNumberUserEdited = false;
        ApplyDefaultTypeNumber();
    }

    private void ApplyDefaultMaxDuration()
    {
        var previous = _applyingDefault;
        _applyingDefault = true;
        NewMaxDurationMinutes = StammdatenCatalogue.Find(NewDesignation, _truppTypes)?.MaxDurationMinutes
            ?? AtemschutzTrupp.DefaultMaxDurationMinutes;
        _applyingDefault = previous;

        // Called explicitly rather than left to OnNewMaxDurationMinutesChanged's cascade: the
        // generated property setter is a no-op when the value doesn't actually change (e.g. the
        // AGT default reapplied on form reset), which would otherwise leave a stale user-edited
        // Abfrage-Intervall in place.
        if (!_controlIntervalUserEdited)
        {
            ApplyDefaultControlInterval();
        }
    }

    // Abfrage-Intervall defaults to a third of the Einsatzzeit -- frequent enough to catch a fast
    // drop while not paging the operator every minute. At least 1 so a very short Einsatzzeit
    // never derives a zero/negative interval.
    private void ApplyDefaultControlInterval()
    {
        var previous = _applyingDefault;
        _applyingDefault = true;
        NewControlIntervalMinutes = Math.Max(1, NewMaxDurationMinutes / 3);
        _applyingDefault = previous;
    }

    // ----- Header reminder: the most urgent next pressure-control across all active trupps -----

    // A Rückzug crew is still under air and still needs pressure checks, so the header reminder
    // and Rückzugsalarm both stay live through Rückzug, not just Im Einsatz.
    public bool HasControlReminder => !IsReadOnly && Trupps.Any(r => r.IsActive || r.IsWithdrawing);

    private ScbaTruppRow? MostUrgentActive => ByControlUrgency().FirstOrDefault();

    /// <summary>The Trupps under air, the most overdue Druckabfrage first.</summary>
    private IEnumerable<ScbaTruppRow> ByControlUrgency() =>
        Trupps.Where(r => r.IsActive || r.IsWithdrawing)
              .OrderBy(r => _session.Incident.ScbaTrupps.First(t => t.Id == r.Id).ControlRemaining(_clock.Now));

    public bool IsAnyControlDue => MostUrgentActive?.IsControlDue ?? false;

    /// <summary>
    /// A Trupp is under air and its next Druckabfrage is still ahead: the header shows it as a
    /// quiet readout. Once it falls due it leaves the readout for a full row instead.
    /// </summary>
    public bool IsControlCountingDown => HasControlReminder && !IsAnyControlDue;

    /// <summary>The Trupp the quiet readout names, Funkrufname first (#417); "—" when none.</summary>
    public string NextControlName => MostUrgentActive?.DisplayName ?? "—";

    /// <summary>Time left until that Trupp's Druckabfrage, for the readout's monospace value.</summary>
    public string NextControlRemaining => MostUrgentActive?.ControlRemainingDisplay ?? "—";

    public string NextControlDisplay
    {
        get
        {
            var urgent = MostUrgentActive;
            if (urgent is null)
            {
                return "—";
            }

            // The Funkrufname, not the Truppnummer, is what identifies the crew being called:
            // two vehicles each send a "Trupp 1" (#417).
            return IsAnyControlDue
                ? $"Druckabfrage fällig: {urgent.DisplayName}"
                : $"Nächste Druckabfrage: {urgent.DisplayName} in {urgent.ControlRemainingDisplay}";
        }
    }

    // ----- #422: the header bars lead to the Trupp they name -----

    /// <summary>
    /// Raised after <see cref="SelectedTrupp"/> has been pointed at the Trupp the operator asked
    /// for, so the workspace can bring the Atemschutz tab forward and the view can scroll its row
    /// into sight. Raised on every request, not only when the selection changes: tapping the bar
    /// again after scrolling away has to scroll back.
    /// </summary>
    public event EventHandler? RevealRequested;

    /// <summary>
    /// The header's Druckabfrage bar was tapped: go to the Trupp whose pressure check is closest
    /// — the same one the bar names.
    /// </summary>
    [RelayCommand]
    private void ShowMostUrgentControl() => Reveal(MostUrgentActive);

    /// <summary>
    /// The Rückzugsalarm banner was tapped: go to the Trupp in alarm. Resolved through the rows'
    /// own <see cref="ScbaTruppRow.IsAlarm"/> rather than <see cref="AlarmingTrupps"/>, so there is
    /// no domain lookup that could miss a row mid-reconciliation.
    /// </summary>
    [RelayCommand]
    private void ShowAlarmingTrupp() => Reveal(Trupps.FirstOrDefault(r => r.IsAlarm));

    // The row whose Druck field a warning-bar jump asked for, until the view takes it (#539).
    private ScbaTruppRow? _pressureFocusRequest;

    /// <summary>
    /// The Trupp whose Druck field should take focus, once: a warning bar was activated and the
    /// next thing the operator types is that Trupp's pressure (#539). Taking it clears it, so
    /// arriving on the tab any other way — arrowing the rail, a sync rebuild — keeps the view's
    /// own initial focus instead of being pulled into an old row.
    /// </summary>
    public ScbaTruppRow? TakePressureFocusRequest()
    {
        var row = _pressureFocusRequest;
        _pressureFocusRequest = null;
        return row;
    }

    /// <summary>
    /// Raised after a Druckkontrolle has been recorded, carrying the Trupp whose Druckabfrage is
    /// due next, or null when none is (#539). The view moves focus there only when the reading
    /// was typed and entered: a DRUCK click leaves the pointer user where they were.
    /// </summary>
    public event EventHandler<PressureRecordedEventArgs>? PressureRecorded;

    private void Reveal(ScbaTruppRow? row)
    {
        if (row is null)
        {
            return;
        }

        // Both bars name a Trupp whose pressure is the next thing to ask for: the Druckabfrage
        // that is due, or the reading of a crew in Rückzugsalarm.
        SelectedTrupp = row;
        _pressureFocusRequest = row;
        RevealRequested?.Invoke(this, EventArgs.Empty);
    }

    private IEnumerable<AtemschutzTrupp> AlarmingTrupps =>
        _session.Incident.ScbaTrupps.Where(t => (t.IsActive || t.IsWithdrawing) && t.IsAlarm(_clock.Now));

    public bool IsAnyAlarm => AlarmingTrupps.Any();

    public string AlarmDisplay
    {
        get
        {
            var trupps = AlarmingTrupps.ToList();
            if (trupps.Count == 0)
            {
                return "—";
            }

            // The row's tile already says RÜCKZUGSALARM, so the text starts with the crew.
            var first = $"{trupps[0].DisplayName}: {AlarmReason(trupps[0])}";
            return trupps.Count == 1 ? first : $"{first}  (+{trupps.Count - 1})";
        }
    }

    /// <summary>
    /// Set by ALARM QUITTIEREN until another Trupp trips the alarm. The banner shows it (#654):
    /// a red banner that has gone quiet must read as acknowledged, not as broken audio.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AlarmAcknowledgeLabel))]
    [NotifyCanExecuteChangedFor(nameof(AcknowledgeAlarmCommand))]
    private bool _isAlarmAcknowledged;

    public string AlarmAcknowledgeLabel => IsAlarmAcknowledged ? "QUITTIERT" : "ALARM QUITTIEREN";

    private bool CanAcknowledgeAlarm => IsAnyAlarm && !IsAlarmAcknowledged;

    [RelayCommand(CanExecute = nameof(CanAcknowledgeAlarm))]
    private void AcknowledgeAlarm()
    {
        // Silences the repeat cadence; the visual banner stays until the trupp is back.
        _lastAlarmAnnouncedAt = null;
        IsAlarmAcknowledged = true;
    }

    private string AlarmReason(AtemschutzTrupp trupp) => trupp.IsTimeAlarm(_clock.Now)
        ? "Einsatzzeit erreicht"
        : $"Rückzugsdruck erreicht ({trupp.LatestPressure} bar)";

    /// <summary>Speaks the Rückzugsalarm cue on its repeat cadence while unacknowledged (#81), and
    /// keeps the banner bindings fresh. A newly-alarming trupp re-arms the cue even after an
    /// earlier ack.</summary>
    private void UpdateAlarm(bool newAlarmTripped)
    {
        if (newAlarmTripped)
        {
            IsAlarmAcknowledged = false;
        }

        if (IsAnyAlarm && !IsAlarmAcknowledged &&
            (_lastAlarmAnnouncedAt is null || _clock.Now - _lastAlarmAnnouncedAt >= RetreatRepeatInterval))
        {
            _alarm.Play(AlarmSound.RetreatAlarm);
            _lastAlarmAnnouncedAt = _clock.Now;
        }
        else if (!IsAnyAlarm)
        {
            _lastAlarmAnnouncedAt = null;
            IsAlarmAcknowledged = false;
        }

        OnPropertyChanged(nameof(IsAnyAlarm));
        OnPropertyChanged(nameof(AlarmDisplay));
        AcknowledgeAlarmCommand.NotifyCanExecuteChanged();
    }

    // Only the read-only rule gates the button; every empty field answers on the press (#412).
    private bool CanAddTrupp => !IsReadOnly;

    /// <summary>Whether the Trupp-Art is still missing, once the operator has asked (#412).</summary>
    /// <summary>Everything this form is still waiting on, on one line beneath its fields (#412).</summary>
    public string? ErrorSummary => ValidationMessages.Summarize(
        NewDesignationError, NewTypeNumberError, NewDuplicateTruppError, NewTruppfuehrerError, NewTruppmannError, NewZweiterTruppmannError, NewEntryPressureError, SubmitError);

    /// <summary>
    /// Why the host refused the last Bereitstellen, or that it never answered. Only a joined device
    /// gets one: its form cannot see a Truppnummer or Funkrufname a peer took a moment earlier.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string? _submitError;

    /// <summary>
    /// Whether the Funkrufname and Trupp-Art name a Trupp that is already in the Überwachung and
    /// not yet abgenommen, once asked (#968). The domain refuses that registration, so the press
    /// says which Trupp it would duplicate instead of throwing. A numbered Trupp-Art's Trupp is
    /// named by its number, not by the Funkrufname box, and a taken number is
    /// <see cref="NewTypeNumberError"/>'s to refuse.
    /// </summary>
    public string? NewDuplicateTruppError =>
        _errorsShown && !IsNamedByNumber && _session.Incident.FindScbaTruppNamed(NewCallSign, NewDesignation) is { } holder
            ? AtemschutzTrupp.AlreadyRegisteredMessage(holder.DisplayName)
            : null;

    public string? NewDesignationError =>
        _errorsShown && string.IsNullOrWhiteSpace(NewDesignation) ? ValidationMessages.Required : null;

    /// <summary>A numbered Trupp-Art's number, missing or already given to another Trupp of that
    /// Trupp-Art in this Einsatz (#995). Silent for every other Trupp-Art, which has no number box.</summary>
    public string? NewTypeNumberError =>
        !_errorsShown || !IsNamedByNumber ? null
        : NewTypeNumber is not { } number || number <= 0 ? ValidationMessages.Required
        : _session.Incident.IsTypeNumberInUse(NewDesignation, number) ? ValidationMessages.TypeNumberInUse
        : null;

    /// <summary>Whether the Truppführer is still missing, once asked (#412).</summary>
    public string? NewTruppfuehrerError =>
        _errorsShown && string.IsNullOrWhiteSpace(NewTruppfuehrer) ? ValidationMessages.Required : null;

    /// <summary>Whether the Truppmann is still missing, once asked (#412).</summary>
    public string? NewTruppmannError =>
        _errorsShown && string.IsNullOrWhiteSpace(NewTruppmann) ? ValidationMessages.Required : null;

    /// <summary>
    /// The per-type crew rule (#398): the domain cannot see the Stammdaten, so this is where "this
    /// Trupp-Typ needs three people" is enforced. An incomplete three-person Trupp now says which
    /// name is missing instead of throwing on the click or greying the button.
    /// </summary>
    public string? NewZweiterTruppmannError =>
        _errorsShown && RequiresThirdMember && string.IsNullOrWhiteSpace(NewZweiterTruppmann)
            ? ValidationMessages.Required
            : null;

    /// <summary>Whether the Einstiegsdruck box was emptied or zeroed, once asked (#412).</summary>
    public string? NewEntryPressureError =>
        _errorsShown && NewEntryPressure <= 0 ? ValidationMessages.EntryPressure : null;

    private IReadOnlyList<TruppMember> BuildCrew() =>
        TruppMember.Crew(NewTruppfuehrer, NewTruppmann, RequiresThirdMember ? NewZweiterTruppmann : null);

    /// <summary>
    /// Turns the field messages on and reports whether the Trupp may be bereitgestellt. The Trupp
    /// number is checked without a message: it is assigned internally and never user-edited
    /// (#217), so there is no field for an operator to correct.
    /// </summary>
    /// <inheritdoc />
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowComposer))]
    [NotifyPropertyChangedFor(nameof(ShowComposerButton))]
    private bool _isNarrow;

    /// <summary>
    /// Whether the narrow layout's Bereitstellen form is open. Eight fields is more than a phone
    /// screen holds alongside the Trupps already under air, and those are what must stay in sight.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowComposer))]
    [NotifyPropertyChangedFor(nameof(ShowComposerButton))]
    private bool _isComposerOpen;

    /// <summary>Whether the dock is on screen: always when wide, only while composing on a phone.</summary>
    public bool ShowComposer => !IsNarrow || IsComposerOpen;

    /// <summary>The phone's "announce a Trupp" affordance, shown exactly when the dock is not.</summary>
    public bool ShowComposerButton => IsNarrow && !IsComposerOpen;

    [RelayCommand(CanExecute = nameof(CanAddTrupp))]
    private void OpenComposer() => IsComposerOpen = true;

    [RelayCommand]
    private void CloseComposer()
    {
        IsComposerOpen = false;
        ShowErrors(false); // a dismissed form must not reopen still complaining
    }

    private bool Validate()
    {
        ShowErrors(true);
        return NewDesignationError is null
               && NewTypeNumberError is null
               && NewDuplicateTruppError is null
               && NewTruppfuehrerError is null
               && NewTruppmannError is null
               && NewZweiterTruppmannError is null
               && NewEntryPressureError is null
               && NewTruppNumber > 0;
    }

    private void RejectSubmit(string reason)
    {
        SubmitError = reason;
        EntrySubmitted?.Invoke(this, EntrySubmittedEventArgs.Rejected);
    }

    private void ShowErrors(bool shown)
    {
        if (!shown)
        {
            SubmitError = null;
        }

        _errorsShown = shown;
        OnPropertyChanged(nameof(NewDesignationError));
        OnPropertyChanged(nameof(ErrorSummary));
        OnPropertyChanged(nameof(NewTypeNumberError));
        OnPropertyChanged(nameof(NewDuplicateTruppError));
        OnPropertyChanged(nameof(NewTruppfuehrerError));
        OnPropertyChanged(nameof(ErrorSummary));
        OnPropertyChanged(nameof(NewTruppmannError));
        OnPropertyChanged(nameof(ErrorSummary));
        OnPropertyChanged(nameof(NewZweiterTruppmannError));
        OnPropertyChanged(nameof(ErrorSummary));
        OnPropertyChanged(nameof(NewEntryPressureError));
        OnPropertyChanged(nameof(ErrorSummary));
    }

    /// <inheritdoc />
    public event EventHandler<EntrySubmittedEventArgs>? EntrySubmitted;

    [RelayCommand(CanExecute = nameof(CanAddTrupp))]
    private async Task AddTruppAsync()
    {
        SubmitError = null;
        if (!Validate())
        {
            EntrySubmitted?.Invoke(this, EntrySubmittedEventArgs.Rejected);
            return;
        }

        var submission = CurrentSubmission();

        // Awaited, so a Trupp the host refuses is never logged as bereitgestellt: the ETB is what the
        // Einsatzbericht reads. The form keeps its input, so the name can be corrected and sent again.
        _registering = true;
        try
        {
            await _session.AddScbaTruppAsync(
                submission.Designation,
                submission.Crew,
                submission.EntryPressure,
                submission.TruppNumber,
                submission.CallSign,
                task: null,
                maxDurationMinutes: submission.MaxDurationMinutes,
                returnPressureBar: submission.ReturnPressureBar,
                pressureControlIntervalMinutes: submission.ControlIntervalMinutes);
        }
        catch (CommandRejectedException ex)
        {
            // A resend refused because the first press did get through: the Stand shows it now.
            _registering = false;
            if (!TryConfirmUnanswered())
            {
                RejectSubmit(ex.Message);
            }

            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // No answer: the host may have taken the Trupp all the same. It is logged the moment a
            // Stand shows it -- possibly one that already arrived during the wait -- and not before.
            _unanswered.Add(submission);
            _registering = false;
            if (!TryConfirmUnanswered())
            {
                RejectSubmit(RemoteIncidentSession.CommandLostReason);
            }

            return;
        }
        finally
        {
            _registering = false;
        }

        _unanswered.RemoveAll(submission.IsSameTruppAs); // sent again and taken now: logged once, here

        FinishLogged(submission);
    }

    /// <summary>
    /// What one press of Bereitstellen sends, taken from the form before anything is awaited. The
    /// ETB line is composed from it, not from a return value; the row itself is rendered by
    /// RefreshTrupps on the Changed event.
    /// </summary>
    private ScbaSubmission CurrentSubmission()
    {
        var crew = BuildCrew();

        // A numbered Trupp-Art is called "CSA-Trupp 1" (#995). The name is copied into the
        // Trupp's own Funkrufname here, so the record keeps it whatever the Stammdaten say later.
        // Validate() has refused an empty number box, so the pattern always matches when numbered.
        var callSign = IsNamedByNumber && NewTypeNumber is { } typeNumber
            ? AtemschutzTrupp.NumberedCallSign(NewDesignation, typeNumber)
            : NewCallSign;
        return new ScbaSubmission(
            NewTruppNumber,
            NewDesignation,
            callSign,
            crew,
            string.Join(" / ", crew.Select(m => m.Name)),
            NewEntryPressure,
            NewMaxDurationMinutes,
            NewReturnPressureBar,
            NewControlIntervalMinutes);
    }

    /// <summary>
    /// Logs a registration that got no answer once the incident shows the host took it, and clears
    /// the form if it still holds that Trupp. False while the Trupp is not (yet) there.
    /// </summary>
    private bool TryConfirmUnanswered()
    {
        // While a press is on the wire its own Stand is not an answer to the earlier one: the press
        // itself decides once it returns.
        if (_registering)
        {
            return false;
        }

        var confirmed = _unanswered.Where(s => _session.Incident.ScbaTrupps.Any(s.Matches)).ToList();

        // All out of the list before the first line is written: writing it raises Changed, which
        // comes back here through RefreshTrupps, and must not find any of them still pending.
        _unanswered.RemoveAll(confirmed.Contains);
        foreach (var submission in confirmed)
        {
            FinishLogged(submission);
        }

        return confirmed.Count > 0;
    }

    /// <summary>
    /// Writes the "bereitgestellt" line for a Trupp the host took, then clears the form if it still
    /// holds that Trupp. Anything typed since -- during the wait, or the next crew -- stays.
    /// </summary>
    private void FinishLogged(ScbaSubmission submission)
    {
        LogBereitgestellt(submission);
        if (FormHolds(submission))
        {
            CompleteSubmit();
        }
        else
        {
            RefreshHeader();
            _onChanged();
        }
    }

    // Read from the raw fields, not through BuildCrew: a field emptied meanwhile is a form that has
    // moved on, not a crew to validate -- TruppMember.Create would throw on it inside Changed.
    private bool FormHolds(ScbaSubmission submission)
    {
        var names = new[] { NewTruppfuehrer, NewTruppmann, RequiresThirdMember ? NewZweiterTruppmann : null }
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => Trimmed(n));
        return string.Equals(Trimmed(NewDesignation), submission.Designation.Trim(), StringComparison.Ordinal)
            && string.Equals(string.Join(" / ", names), submission.MembersDisplay, StringComparison.Ordinal);
    }

    private static string Trimmed(string? value) => value?.Trim() ?? string.Empty;

    private void LogBereitgestellt(ScbaSubmission submission) =>
        _session.AddJournalEntry(
            EtbDirection.System,
            $"{AtemschutzTrupp.FormatDisplayName(submission.CallSign, submission.Designation)} bereitgestellt: {submission.MembersDisplay}, Einstiegsdruck {submission.EntryPressure} bar",
            from: submission.CallSign,
            to: null);

    private void CompleteSubmit()
    {
        _maxDurationUserEdited = false;
        _controlIntervalUserEdited = false;

        // _typeNumberUserEdited needs no reset here: clearing NewDesignation below does it.
        NewDesignation = string.Empty;
        NewTruppfuehrer = string.Empty;
        NewTruppmann = string.Empty;
        NewZweiterTruppmann = string.Empty;
        NewCallSign = null;
        NewEntryPressure = 300;
        NewReturnPressureBar = _settings.ReturnPressureBar;

        NewTruppNumber = _session.Incident.NextFreeScbaTruppNumber(); // sets up the *next* Trupp's number
        ShowErrors(false); // the cleared form must not read as a fresh complaint

        // Reached only once a Trupp is actually bereitgestellt, so this is where the phone's form
        // closes and hands the screen back to the Trupps under air.
        IsComposerOpen = false;
        ApplyDefaultMaxDuration(); // empty designation => AGT default; also re-derives the interval
        RefreshHeader();
        _onChanged();
        EntrySubmitted?.Invoke(this, EntrySubmittedEventArgs.Succeeded);
    }

    private ScbaTruppRow CreateRow(AtemschutzTrupp trupp) =>
        new(
            trupp,
            _clock,
            IsReadOnly,
            () => Start(trupp.Id),
            (bar, location) => RecordPressure(trupp.Id, bar, location),
            () => Withdraw(trupp.Id),
            () => MarkRemoved(trupp.Id),
            SafetyChoicesFor(trupp),
            SafetyTruppHintFor(trupp),
            CoveredTruppsFor(trupp),
            TruppTypeChoicesFor(trupp),
            safetyTruppId => AssignSafetyTrupp(trupp.Id, safetyTruppId));

    /// <summary>The Trupp-Art flyout entries for one row (#835): today's Trupp-Arten, plus the
    /// Trupp's own when the Stammdaten no longer list it, so the record is shown, never lost. A
    /// Trupp-Art that would give the Trupp the name of another Trupp not yet abgenommen is left out
    /// (#968): "HLF 1 · Angriffstrupp" twice is the one change the domain refuses.</summary>
    private List<TruppTypeChoice> TruppTypeChoicesFor(AtemschutzTrupp trupp) =>
        StammdatenCatalogue.Including(TruppTypeOptions, trupp.Designation)
            .Where(name => _session.Incident.FindScbaTruppNamed(trupp.CallSign, name, trupp.Id) is null
                           || string.Equals(name, trupp.Designation, StringComparison.Ordinal))
            .Select(name => new TruppTypeChoice(
                name,
                string.Equals(name, trupp.Designation, StringComparison.Ordinal),
                chosen => ChangeTruppTypeAsync(trupp.Id, chosen)))
            .ToList();

    /// <summary>The flyout entries for one row: "— kein —", then every other Trupp still
    /// bereitgestellt and without a Sicherheitstrupp of its own (#834), ordered by Truppnummer.
    /// Each entry carries the command that designates it, so the flyout's item template binds
    /// against the entry and never has to reach back out of the popup's visual tree.</summary>
    private List<SafetyTruppChoice> SafetyChoicesFor(AtemschutzTrupp trupp)
    {
        void Select(Guid? safetyTruppId) => AssignSafetyTrupp(trupp.Id, safetyTruppId);

        var choices = new List<SafetyTruppChoice>
        {
            new(null, SafetyTruppChoice.NoneDisplay, trupp.SafetyTruppId is null, Select),
        };
        choices.AddRange(
            _session.Incident.ScbaTrupps
                .Where(t => t.Id != trupp.Id && t.IsWaiting && t.SafetyTruppId is null)
                .OrderBy(t => t.TruppNumber)
                .Select(Choice));

        // Keep a Sicherheitstrupp that has since gone under air in the list, so the recorded
        // assignment stays visible and re-selectable at exactly the moment it matters most -- the
        // same reasoning as StammdatenCatalogue.Including for a value the Stammdaten no longer
        // offer.
        if (trupp.SafetyTruppId is { } assignedId
            && choices.TrueForAll(c => c.Id != assignedId)
            && _session.Incident.FindScbaTruppOrDefault(assignedId) is { } assigned)
        {
            choices.Add(Choice(assigned));
        }

        return choices;

        SafetyTruppChoice Choice(AtemschutzTrupp t) =>
            new(t.Id, t.DisplayName, t.Id == trupp.SafetyTruppId, Select);
    }

    /// <summary>The amber line under one row's picker. Only one fits in the column, so the most
    /// urgent wins: no cover at all beats a cover that has left Bereitstellung, which beats a cover
    /// that is being shared. Never a block — the Einsatzleiter decides, the app records.</summary>
    private string? SafetyTruppHintFor(AtemschutzTrupp trupp)
    {
        if (trupp.SafetyTruppId is not { } assignedId)
        {
            return trupp.IsActive || trupp.IsWithdrawing ? "kein Sicherheitstrupp" : null;
        }

        // A dangling id says nothing useful to the Einsatzleiter, so it says nothing at all.
        if (_session.Incident.FindScbaTruppOrDefault(assignedId) is not { } assigned)
        {
            return null;
        }

        if (!assigned.IsWaiting)
        {
            return "nicht mehr bereitgestellt";
        }

        var alsoCovered = _session.Incident.ScbaTrupps
            .Where(t => t.Id != trupp.Id && t.SafetyTruppId == assignedId && !t.IsReturned)
            .OrderBy(t => t.TruppNumber)
            .Select(t => t.DisplayName)
            .ToList();

        return alsoCovered.Count > 0 ? $"deckt auch {string.Join(", ", alsoCovered)}" : null;
    }

    /// <summary>The Trupps <paramref name="trupp"/> stands by for as Sicherheitstrupp, by name, or
    /// null when it stands by for nobody — the same rule the domain refuses a chain of cover with
    /// (#834).</summary>
    private string? CoveredTruppsFor(AtemschutzTrupp trupp) =>
        _session.Incident.IsStandingByAsScbaSafetyTrupp(trupp.Id)
            ? string.Join(
                ", ",
                _session.Incident.ScbaTrupps
                    .Where(t => t.SafetyTruppId == trupp.Id && !t.IsReturned)
                    .OrderBy(t => t.TruppNumber)
                    .Select(t => t.DisplayName))
            : null;

    /// <summary>
    /// Gives a Trupp another Trupp-Art (#835) and writes the ETB line. The new Trupp-Art's
    /// Einsatzzeit and the Abfrage-Intervall derived from it are read off today's Stammdaten the
    /// way the registration form reads them; the domain takes them over only while the Trupp still
    /// waits, so the line names the Einsatzzeit only when it really changed. On a joined device the
    /// line waits for the host's answer: a change it refused gets none (#968).
    /// </summary>
    private async Task ChangeTruppTypeAsync(Guid truppId, string designation)
    {
        // Inert rather than throwing, as AssignSafetyTrupp is: a programmatic Execute bypasses the
        // hidden button, and re-choosing the Trupp-Art in force writes no line. A flyout opened
        // before another device took the name holds an entry the domain would refuse (#968).
        var incident = _session.Incident;
        if (IsReadOnly
            || incident.FindScbaTruppOrDefault(truppId) is not { IsReturned: false } trupp
            || string.Equals(trupp.Designation, designation, StringComparison.Ordinal)
            || incident.FindScbaTruppNamed(trupp.CallSign, designation, truppId) is not null)
        {
            return;
        }

        var maxDuration = StammdatenCatalogue.Find(designation, _truppTypes)?.MaxDurationMinutes
            ?? AtemschutzTrupp.DefaultMaxDurationMinutes;
        var interval = Math.Max(1, maxDuration / 3);

        // Read before mutating: the mutation raises Changed, which rebuilds every row.
        // The name as it read until now, which already carries the old Trupp-Art: the Funkrufname
        // alone does not say which of a Fahrzeug's Trupps changed (#968).
        var text = $"Trupp-Art von {trupp.DisplayName} gewechselt: jetzt {designation}";
        if (trupp.IsWaiting && maxDuration != trupp.MaxDurationMinutes)
        {
            text += $", Einsatzzeit {maxDuration} Min.";
        }

        var callSign = trupp.CallSign;
        var accepted = await _session.ChangeScbaTruppTypeAsync(truppId, designation, maxDuration, interval);

        // A lost answer is no refusal: if the Stand shows the new Trupp-Art, the host made the change.
        // The refusal itself is already the workspace banner.
        if (!accepted
            && !string.Equals(_session.Incident.FindScbaTruppOrDefault(truppId)?.Designation, designation, StringComparison.Ordinal))
        {
            return;
        }

        _session.AddJournalEntry(EtbDirection.System, text, from: callSign);
        _onChanged();
    }

    private void AssignSafetyTrupp(Guid truppId, Guid? safetyTruppId)
    {
        // A closed incident is a historical record: inert rather than throwing. The flyout button
        // is already disabled, but the guard belongs here too because a programmatic Execute
        // bypasses CanExecute — the same rule ForceRow's setters follow. Picking the entry already
        // in force is likewise a no-op, so re-choosing it writes no second ETB line.
        if (IsReadOnly)
        {
            return;
        }

        var incident = _session.Incident;
        if (incident.FindScbaTruppOrDefault(truppId) is not { } trupp
            || trupp.SafetyTruppId == safetyTruppId)
        {
            return;
        }

        // Read all three labels before mutating: the mutation raises Changed, which rebuilds every
        // row, and on a joined device the local snapshot is replaced wholesale.
        var covered = trupp.DisplayName;
        var coveredCallSign = trupp.CallSign;
        var previous = trupp.SafetyTruppId is { } previousId
            ? incident.FindScbaTruppOrDefault(previousId)
            : null;
        var next = safetyTruppId is { } nextId ? incident.FindScbaTruppOrDefault(nextId) : null;

        // Whoever the entry is radioed from: the newly posted Sicherheitstrupp, or the one
        // being stood down when there is no successor.
        var origin = next ?? previous;

        var text = previous is null
            ? $"Sicherheitstrupp für {covered} festgelegt: {Label(next)}"
            : next is null
                ? $"Sicherheitstrupp für {covered} aufgehoben: bisher {Label(previous)}"
                : $"Sicherheitstrupp für {covered} gewechselt: bisher {Label(previous)}, jetzt {Label(next)}";

        _session.SetScbaSafetyTrupp(truppId, safetyTruppId);
        _session.AddJournalEntry(
            EtbDirection.System, text, from: origin?.CallSign, to: coveredCallSign);
        _onChanged();

        static string Label(AtemschutzTrupp? t) => t?.DisplayName ?? "unbekannt";
    }

    // Display name/call-sign for the ETB line are read from the current snapshot before mutating
    // (they don't change once registered) — so this works whether the trupp lives in a local
    // aggregate or a host snapshot.
    private (string DisplayName, string? CallSign) TruppLabel(Guid truppId)
    {
        var trupp = _session.Incident.ScbaTrupps.First(t => t.Id == truppId);
        return (trupp.DisplayName, trupp.CallSign);
    }

    private void Start(Guid truppId)
    {
        var incident = _session.Incident;
        var (displayName, callSign) = TruppLabel(truppId);
        var safety = incident.FindScbaTruppOrDefault(truppId)?.SafetyTruppId is { } safetyId
            ? incident.FindScbaTruppOrDefault(safetyId)
            : null;

        // The Trupps this one was standing by for, read before the mutation rebuilds the rows.
        // Start is the only transition that needs this hook: a Trupp stands by while it is
        // bereitgestellt, and Start is the sole way out of that state -- Withdraw requires
        // IsActive and MarkRemoved requires IsWithdrawing, so both are strictly downstream and
        // would only repeat a loss already recorded here.
        var uncovered = incident.ScbaTrupps
            .Where(t => t.Id != truppId && t.SafetyTruppId == truppId && !t.IsReturned)
            .OrderBy(t => t.TruppNumber)
            .Select(t => (Name: t.DisplayName, t.CallSign))
            .ToList();

        _session.StartScbaTrupp(truppId);

        // Naming the Sicherheitstrupp on the "im Einsatz" line, and naming its absence, is the
        // point of #399: this is the line the Einsatzbericht is read for afterwards.
        var startText = safety is null
            ? $"{displayName} im Einsatz, ohne Sicherheitstrupp"
            : $"{displayName} im Einsatz, Sicherheitstrupp: {safety.DisplayName}";
        _session.AddJournalEntry(EtbDirection.System, startText, from: callSign, to: null);

        foreach (var (uncoveredName, uncoveredCallSign) in uncovered)
        {
            _session.AddJournalEntry(
                EtbDirection.System,
                $"{displayName} geht selbst unter Atemschutz — {uncoveredName} ist ohne Sicherheitstrupp",
                from: callSign,
                to: uncoveredCallSign);
        }

        RefreshHeader();
        _onChanged();
    }

    private void RecordPressure(Guid truppId, int bar, string? location)
    {
        var (displayName, callSign) = TruppLabel(truppId);
        _session.RecordScbaPressure(truppId, bar, location);
        var text = location is null
            ? $"Druckkontrolle {displayName}: {bar} bar"
            : $"Druckkontrolle {displayName}: {bar} bar – {location}";
        _session.AddJournalEntry(
            EtbDirection.System,
            text,
            from: callSign,
            to: null);
        var tripped = LogNewAlarms(); // a low reading may immediately trip the Rückzugsdruck alarm
        UpdateAlarm(tripped);
        RefreshHeader();
        _onChanged();

        // The recorded Trupp is no longer due, so it cannot come back as its own successor.
        PressureRecorded?.Invoke(this, new PressureRecordedEventArgs(
            ByControlUrgency().FirstOrDefault(r => r.Id != truppId && r.IsControlDue)));
    }

    private void Withdraw(Guid truppId)
    {
        var (displayName, callSign) = TruppLabel(truppId);
        _session.WithdrawScbaTrupp(truppId);
        _session.AddJournalEntry(
            EtbDirection.System,
            $"{displayName} Rückzug",
            from: callSign,
            to: null);
        RefreshHeader();
        _onChanged();
    }

    private void MarkRemoved(Guid truppId)
    {
        var (displayName, callSign) = TruppLabel(truppId);
        _session.MarkScbaRemoved(truppId);
        _session.AddJournalEntry(
            EtbDirection.System,
            $"{displayName} abgenommen",
            from: callSign,
            to: null);
        UpdateAlarm(newAlarmTripped: false); // a removed trupp may clear the last alarm
        RefreshHeader();
        _onChanged();
    }

    /// <summary>
    /// Brings the rows in line with the incident on any change — this device's edit, or another's —
    /// reconciling by id and updating in place rather
    /// than Clear()+re-add (#294). <c>Clear()</c> raises a Reset, which makes Avalonia tear down and
    /// re-realise every container — and since the Sicherheitstrupp picker writes to the domain from
    /// inside its own selection event, that tore the ComboBox down mid-selection and left its popup
    /// stranded on screen holding the pointer grab, freezing the app. Reconciling is also what
    /// EtbViewModel.Sync already does, and it keeps selection, focus and scroll position across a
    /// change made anywhere in the incident.
    /// </summary>
    private void RefreshTrupps()
    {
        var trupps = _session.Incident.ScbaTrupps;
        for (var i = 0; i < trupps.Count; i++)
        {
            var trupp = trupps[i];

            // Trupps are only ever appended (there is no remove), so a mismatch here means the row
            // is new. Rebuilding the tail from that point keeps the reconciliation honest if that
            // ever stops being true.
            if (i < Trupps.Count && Trupps[i].Id != trupp.Id)
            {
                while (Trupps.Count > i)
                {
                    Trupps.RemoveAt(Trupps.Count - 1);
                }
            }

            if (i < Trupps.Count)
            {
                Trupps[i].Update(
                    trupp, SafetyChoicesFor(trupp), SafetyTruppHintFor(trupp), CoveredTruppsFor(trupp), TruppTypeChoicesFor(trupp));
            }
            else
            {
                Trupps.Add(CreateRow(trupp));
            }
        }

        while (Trupps.Count > trupps.Count)
        {
            Trupps.RemoveAt(Trupps.Count - 1);
        }

        // Another device may have just taken the suggested number -- re-suggest (#217: the number
        // is never user-edited, so there is nothing to clobber).
        NewTruppNumber = _session.Incident.NextFreeScbaTruppNumber();

        // The same for a numbered Trupp-Art's number (#995) -- but that one is user-edited, so a
        // number somebody typed stays, and the press tells them if it has been taken meanwhile.
        if (!_typeNumberUserEdited)
        {
            ApplyDefaultTypeNumber();
        }

        // Replaced only when the list really differs: swapping an ItemsSource under an open
        // dropdown is what froze the Atemschutz picker in #408.
        var callSigns = CallSignsOfForces(_session.Incident);
        if (!callSigns.SequenceEqual(CallSignOptions, StringComparer.Ordinal))
        {
            CallSignOptions = callSigns;
            OnPropertyChanged(nameof(CallSignOptions));
        }

        // A Trupp abgenommen or renamed elsewhere may have freed, or taken, the name on the form.
        OnPropertyChanged(nameof(NewDuplicateTruppError));
        OnPropertyChanged(nameof(ErrorSummary));
        RefreshHeader();

        // A Stand that shows a Trupp whose answer was lost is the answer.
        TryConfirmUnanswered();
    }

    private static string[] CallSignsOfForces(Domain.Incident incident) =>
        incident.Forces
            .Select(f => f.CallSign?.Trim())
            .OfType<string>()
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private void RefreshHeader()
    {
        OnPropertyChanged(nameof(HasControlReminder));
        OnPropertyChanged(nameof(IsAnyControlDue));
        OnPropertyChanged(nameof(NextControlDisplay));
        OnPropertyChanged(nameof(IsControlCountingDown));
        OnPropertyChanged(nameof(NextControlName));
        OnPropertyChanged(nameof(NextControlRemaining));
    }

    private void OnTick()
    {
        foreach (var row in Trupps)
        {
            row.Refresh();
        }

        RefreshHeader();
        var tripped = LogNewAlarms();
        UpdateAlarm(tripped);
        AnnounceControlDue();
        if (tripped)
        {
            _onChanged();
        }
    }

    /// <summary>Plays a cue once per Druckabfrage due-crossing per Trupp. Unlike <see cref="LogNewAlarms"/>
    /// this is local feedback, not a journal write, so it runs on joined clients too (not gated on
    /// IsRemote) — only a closed/read-only workspace stays silent.</summary>
    private void AnnounceControlDue()
    {
        if (IsReadOnly)
        {
            return;
        }

        foreach (var trupp in _session.Incident.ScbaTrupps)
        {
            if ((trupp.IsActive || trupp.IsWithdrawing) && trupp.IsControlDue(_clock.Now))
            {
                if (_controlDueAnnounced.Add(trupp.Id))
                {
                    _alarm.Play(AlarmSound.PressureCheckDue);
                }
            }
            else
            {
                _controlDueAnnounced.Remove(trupp.Id);
            }
        }
    }

    /// <summary>Appends one ETB entry per Trupp that has newly entered the alarm state.
    /// Returns whether anything was logged (so callers can persist). No-op when read-only.</summary>
    private bool LogNewAlarms()
    {
        // Only the authoritative device auto-logs alarms; a joined client would double-log (§ IsRemote).
        if (IsReadOnly || _session.IsRemote)
        {
            return false;
        }

        var logged = false;
        foreach (var trupp in _session.Incident.ScbaTrupps)
        {
            if (!(trupp.IsActive || trupp.IsWithdrawing) || !trupp.IsAlarm(_clock.Now) || !_alarmLogged.Add(trupp.Id))
            {
                continue;
            }

            var reason = AlarmReason(trupp);
            _session.AddJournalEntry(
                EtbDirection.System,
                $"Rückzugsalarm {trupp.DisplayName}: {reason}",
                from: null,
                to: trupp.CallSign);
            logged = true;
        }

        return logged;
    }

    public void Dispose()
    {
        _session.Changed -= RefreshTrupps;
        _subscription?.Dispose();
    }

    /// <summary>One press of Bereitstellen, as sent, so a lost answer can be recognised later.</summary>
    private sealed record ScbaSubmission(
        int TruppNumber,
        string Designation,
        string? CallSign,
        IReadOnlyList<TruppMember> Crew,
        string MembersDisplay,
        int EntryPressure,
        int MaxDurationMinutes,
        int ReturnPressureBar,
        int ControlIntervalMinutes)
    {
        /// <summary>Whether <paramref name="trupp"/> is this registration, as the host stored it.</summary>
        public bool Matches(AtemschutzTrupp trupp) =>
            trupp.TruppNumber == TruppNumber && IsSameName(trupp.Designation, trupp.CallSign, trupp.MembersDisplay);

        /// <summary>
        /// The same Trupp in the form: its Trupp-Art and crew. Not the numbers or a numbered name,
        /// which a refresh moves on to the next free one while the press waits for its answer.
        /// </summary>
        public bool IsSameTruppAs(ScbaSubmission other) =>
            string.Equals(other.Designation.Trim(), Designation.Trim(), StringComparison.Ordinal)
            && string.Equals(other.MembersDisplay, MembersDisplay, StringComparison.Ordinal);

        // Compared the way AtemschutzTrupp.Register stores them: trimmed, a blank Funkrufname as none.
        private bool IsSameName(string designation, string? callSign, string membersDisplay) =>
            string.Equals(designation, Designation.Trim(), StringComparison.Ordinal)
            && string.Equals(callSign, string.IsNullOrWhiteSpace(CallSign) ? null : CallSign.Trim(), StringComparison.Ordinal)
            && string.Equals(membersDisplay, MembersDisplay, StringComparison.Ordinal);
    }
}
