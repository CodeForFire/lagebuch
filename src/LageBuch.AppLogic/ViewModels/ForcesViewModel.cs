using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services;
using LageBuch.Domain;
using LageBuch.Domain.Time;
using LageBuch.Persistence.MasterData;

using LageBuch.Sync;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>
/// One row of the Kräfteübersicht. Status and Bemerkung move while the Einsatz runs -- a unit goes
/// from Alarmiert to Im Einsatz -- so they are settable and write straight through to the domain,
/// following the ScbaTruppRow pattern.
/// </summary>
/// <remarks>
/// The Stärke numbers (#76) behave differently on purpose: a strength correction spans three
/// fields and is one reportable event, so the setters only update local state and
/// <see cref="CommitStrength"/> performs the single domain write (and ETB entry). The view binds
/// the commit to an explicit Übernehmen action rather than to cell focus, so tabbing through the
/// fields cannot litter the journal with intermediate 0/6/6 → 1/6/6 → ... entries. A closed
/// incident is a historical record: setters and commit are inert instead of throwing, because the
/// grid binds two-way and must survive a stray edit.
/// </remarks>
public sealed partial class ForceRow : ObservableObject
{
    private readonly Action<string?, string?> _onEdited;
    private readonly Action<int, int, int, int> _onStrengthEdited;
    private readonly Action _onRemoved;
    private readonly Action<Guid?> _onMoved;
    private readonly Action<string?> _onVehicleTypeSet;

    public ForceRow(
        Domain.ForceUnit unit,
        IReadOnlyList<string> statusOptions,
        bool isReadOnly,
        Action<string?, string?> onEdited,
        Action<int, int, int, int> onStrengthEdited,
        Action onRemoved,
        Domain.Incident incident,
        Action<Guid?> onMoved,
        Action<string?> onVehicleTypeSet)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(onMoved);
        ArgumentNullException.ThrowIfNull(onVehicleTypeSet);
        Id = unit.Id;
        Brigade = unit.Brigade;
        CallSign = unit.CallSign;

        // The Status cell is a closed ComboBox, so a status the Stammdaten no longer list has
        // nothing to select and renders blank -- the unit's recorded status simply disappears from
        // the grid. Carrying it as an extra option keeps it visible and selectable. (#302, #337)
        StatusOptions = StammdatenCatalogue.Including(statusOptions, unit.Status);
        IsReadOnly = isReadOnly;
        _onEdited = onEdited;
        _onStrengthEdited = onStrengthEdited;
        _onRemoved = onRemoved;
        _onMoved = onMoved;
        _onVehicleTypeSet = onVehicleTypeSet;
        (NodeChoices, NodeLabel) = BuildNode(unit, incident);
        _placedNodeId = ViewModels.NodeChoices.CurrentNodeId(NodeChoices);
        Edits = unit.Edits;
        _syncedStrength = StrengthOf(unit);
        _zugfuehrerCount = unit.ZugfuehrerCount;
        _officerCount = unit.OfficerCount;
        _mannschaftCount = unit.MannschaftCount;
        _scbaCount = unit.ScbaCount;
        _status = unit.Status;
        _notes = unit.Notes;
        _recordedVehicleType = unit.VehicleType;
        VehicleTypeOptions = VehicleTypeChoices.For(unit.VehicleType);
        _vehicleTypeChoice = VehicleTypeChoices.Of(unit.VehicleType);
    }

    // Set while Update() writes the incident's values into the row, so the Status/Notes setters do
    // not push what was only just pulled back to the session as a new edit (#294).
    private bool _pulling;

    // The Stärke the row last read from the incident. The four count fields double as the strength
    // editor's input, so Update() overwrites them only when the incident's Stärke actually moved:
    // a correction half-typed into the editor survives a change made elsewhere in the Einsatz.
    private (int Zugfuehrer, int Officer, int Mannschaft, int Scba) _syncedStrength;

    private static (int Zugfuehrer, int Officer, int Mannschaft, int Scba) StrengthOf(Domain.ForceUnit unit) =>
        (unit.ZugfuehrerCount, unit.OfficerCount, unit.MannschaftCount, unit.ScbaCount);

    /// <summary>
    /// Brings a kept row in line with its unit after a change anywhere in the incident (#294),
    /// instead of the row being thrown away and rebuilt.
    /// </summary>
    /// <remarks>
    /// <paramref name="unit"/> may be a different instance than the one the row was built from: a
    /// joined device rebuilds its whole aggregate from each snapshot. Brigade and Funkrufname are
    /// not touched -- no session operation changes them.
    /// </remarks>
    public void Update(Domain.ForceUnit unit, IReadOnlyList<string> statusOptions, Domain.Incident incident)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(statusOptions);
        ArgumentNullException.ThrowIfNull(incident);

        // Options first, so a status set elsewhere that the Stammdaten do not list already has an
        // entry to select when Status changes. Replaced only when the list really differs: swapping
        // a ComboBox's ItemsSource under it is what froze the Atemschutz picker in #408.
        var options = StammdatenCatalogue.Including(statusOptions, unit.Status);
        if (!options.SequenceEqual(StatusOptions, StringComparer.Ordinal))
        {
            StatusOptions = options;
            OnPropertyChanged(nameof(StatusOptions));
        }

        // Same rule for the Abschnitt picker: its Flyout is rebuilt from NodeChoices, so it is
        // replaced only when the entries, their labels or the current mark really differ.
        var (choices, label) = BuildNode(unit, incident);
        if (!ViewModels.NodeChoices.SameEntries(choices, NodeChoices))
        {
            NodeChoices = choices;
            _placedNodeId = ViewModels.NodeChoices.CurrentNodeId(choices);
            OnPropertyChanged(nameof(NodeChoices));
        }

        if (!string.Equals(label, NodeLabel, StringComparison.Ordinal))
        {
            NodeLabel = label;
            OnPropertyChanged(nameof(NodeLabel));
            OnPropertyChanged(nameof(NodeCellLabel));
        }

        // The Fahrzeugtyp picker follows the same rule as the Status options above (#886).
        var vehicleTypes = VehicleTypeChoices.For(unit.VehicleType);
        if (!vehicleTypes.SequenceEqual(VehicleTypeOptions, StringComparer.Ordinal))
        {
            VehicleTypeOptions = vehicleTypes;
            OnPropertyChanged(nameof(VehicleTypeOptions));
        }

        _recordedVehicleType = unit.VehicleType;
        _pulling = true;
        try
        {
            Status = unit.Status;
            Notes = unit.Notes;
            VehicleTypeChoice = VehicleTypeChoices.Of(unit.VehicleType);
        }
        finally
        {
            _pulling = false;
        }

        var strength = StrengthOf(unit);
        if (strength != _syncedStrength)
        {
            _syncedStrength = strength;
            ZugfuehrerCount = strength.Zugfuehrer;
            OfficerCount = strength.Officer;
            MannschaftCount = strength.Mannschaft;
            ScbaCount = strength.Scba;
        }

        if (!ReferenceEquals(Edits, unit.Edits))
        {
            Edits = unit.Edits;
            OnPropertyChanged(nameof(Edits));
            OnPropertyChanged(nameof(HasHistory));
            OnPropertyChanged(nameof(EditLines));
        }
    }

    private (IReadOnlyList<NodeChoice> Choices, string Label) BuildNode(Domain.ForceUnit unit, Domain.Incident incident)
    {
        var choices = ViewModels.NodeChoices.Build(incident, unit.NodeId, MoveTo);
        return (choices, ViewModels.NodeChoices.LabelOf(incident, choices));
    }

    // The Abschnitt the unit counts as sitting in: a hostile NodeId (missing, dissolved, Partner)
    // reads as none, the same as ReportingLine.UnplacedUnits.
    private Guid? _placedNodeId;

    // A closed Einsatz is a historical record, so a stray selection is inert instead of throwing.
    private void MoveTo(Guid? nodeId)
    {
        if (IsReadOnly || nodeId == _placedNodeId)
        {
            return;
        }

        _onMoved(nodeId);
    }

    /// <summary>The Abschnitt picker's entries (shared with the Führung board); replaced only on a real change.</summary>
    public IReadOnlyList<NodeChoice> NodeChoices { get; private set; }

    /// <summary>Where the unit sits, for the picker; <see cref="ViewModels.NodeChoices.UnplacedLabel"/> when it is in no Abschnitt.</summary>
    public string NodeLabel { get; private set; }

    /// <summary>
    /// <see cref="NodeLabel"/> for the grid's narrow ABSCHNITT column: "—" for an unplaced unit, where
    /// "— nicht zugeordnet —" would be cut to "— nicht zugeordn…". The phone card has the room.
    /// </summary>
    public string NodeCellLabel => _placedNodeId is null ? "—" : NodeLabel;

    public Guid Id { get; }

    public string Brigade { get; }

    public string? CallSign { get; }

    public bool IsReadOnly { get; }

    /// <summary>Wert-Historie der Stärke (#76), für die Verlauf-Anzeige.</summary>
    public IReadOnlyList<Domain.ForceUnitStrengthEdit> Edits { get; private set; }

    /// <summary>The Verlauf affordance only makes sense once something was corrected.</summary>
    public bool HasHistory => Edits.Count > 0;

    /// <summary>
    /// Nullable so an empty edit field means 0 (e.g. all AGT withdrawn) and the placeholder shows
    /// instead of a permanent "0". The view filters input to digits; null only ever comes from an
    /// emptied field or a fresh form.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalCount))]
    [NotifyPropertyChangedFor(nameof(StrengthText))]
    [NotifyPropertyChangedFor(nameof(StrengthPrefixText))]
    private int? _zugfuehrerCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalCount))]
    [NotifyPropertyChangedFor(nameof(StrengthText))]
    [NotifyPropertyChangedFor(nameof(StrengthPrefixText))]
    private int? _officerCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalCount))]
    [NotifyPropertyChangedFor(nameof(StrengthText))]
    [NotifyPropertyChangedFor(nameof(StrengthPrefixText))]
    private int? _mannschaftCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StrengthText))]
    private int? _scbaCount;

    /// <summary>Gesamtstärke — derived, never edited directly.</summary>
    public int TotalCount => (ZugfuehrerCount ?? 0) + (OfficerCount ?? 0) + (MannschaftCount ?? 0);

    /// <summary>The #216 format: Zugführer/Führungskräfte/Mannschaft/Gesamt.</summary>
    public string StrengthText => $"{ZugfuehrerCount ?? 0}/{OfficerCount ?? 0}/{MannschaftCount ?? 0}/{TotalCount}";

    /// <summary>
    /// Everything in <see cref="StrengthText"/> up to (and including) the trailing "/" before
    /// Gesamt, so the view can bind Gesamt as its own bold+underlined run (#233), same split as
    /// <see cref="ForcesViewModel.TotalStrengthPrefixText"/>.
    /// </summary>
    public string StrengthPrefixText => $"{ZugfuehrerCount ?? 0}/{OfficerCount ?? 0}/{MannschaftCount ?? 0}/";

    /// <summary>
    /// Carried on the row rather than read off the parent: a DataGrid cell template binds against
    /// the row, and reaching back up to the ForcesViewModel from inside it is a brittle
    /// $parent expression for no gain.
    /// </summary>
    public IReadOnlyList<string> StatusOptions { get; private set; }

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private string? _notes;

    /// <summary>The Fahrzeugtyp picker's entries (#886): none, then the catalogue, plus a recorded type it lacks.</summary>
    public IReadOnlyList<string> VehicleTypeOptions { get; private set; }

    // The type the incident holds, so a pick of the same entry writes nothing to the ETB.
    private string? _recordedVehicleType;

    /// <summary>
    /// The Fahrzeugtyp the unit's taktisches Zeichen shows, as the picker's entry (#886). Picking
    /// another one records it in the Einsatz at once, with its ETB entry.
    /// </summary>
    [ObservableProperty]
    private string? _vehicleTypeChoice;

    public string VehicleTypeAutomationName => $"Fahrzeugtyp von {CallSign ?? Brigade}";

    // A null pick is the ComboBox losing its selection while its list is replaced, not the
    // Lagebuchführer clearing the type: that is what the "ohne Typ" entry is for.
    partial void OnVehicleTypeChoiceChanged(string? value)
    {
        if (IsReadOnly || _pulling || value is null)
        {
            return;
        }

        var type = VehicleTypeChoices.ToStored(value);
        if (!string.Equals(type, _recordedVehicleType, StringComparison.Ordinal))
        {
            _onVehicleTypeSet(type);
        }
    }

    partial void OnStatusChanged(string? value) => PushStatusNotes();

    partial void OnNotesChanged(string? value) => PushStatusNotes();

    /// <summary>
    /// Writes both fields through on any edit. A closed incident is a historical record, so the
    /// push is skipped rather than throwing: the grid binds two-way, and a stray edit on a
    /// read-only row must not take the app down.
    /// </summary>
    private void PushStatusNotes()
    {
        if (IsReadOnly || _pulling)
        {
            return;
        }

        _onEdited(Status, Notes);
    }

    /// <summary>Commits the current ZF/GF/Mann/AGT values as one correction (#76, #216). An emptied
    /// field counts as 0 -- clearing AGT is how all Trupps get withdrawn.</summary>
    public void CommitStrength()
    {
        if (IsReadOnly)
        {
            return;
        }

        _onStrengthEdited(ZugfuehrerCount ?? 0, OfficerCount ?? 0, MannschaftCount ?? 0, ScbaCount ?? 0);
    }

    /// <summary>XAML entry point for the strength editor's Übernehmen button.</summary>
    [RelayCommand]
    private void ApplyStrengthEdit() => CommitStrength();

    /// <summary>
    /// Puts the Stärke the incident holds back into the four counts (#651). The strength editor
    /// edits them in place, so a correction dismissed without ÜBERNEHMEN would otherwise stay in
    /// the grid row while the session and the header total keep the stored one. After ÜBERNEHMEN
    /// the stored Stärke already is the correction, so this keeps it.
    /// </summary>
    public void RevertStrength()
    {
        ZugfuehrerCount = _syncedStrength.Zugfuehrer;
        OfficerCount = _syncedStrength.Officer;
        MannschaftCount = _syncedStrength.Mannschaft;
        ScbaCount = _syncedStrength.Scba;
    }

    /// <summary>Takes the unit back completely (#76 follow-up). A closed Einsatz is a historical
    /// record: inert rather than throwing, same rule as the strength setters. The body guard also
    /// covers a programmatic Execute, which bypasses CanExecute.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (!CanRemove)
        {
            return;
        }

        _onRemoved();
    }

    private bool CanRemove => !IsReadOnly;

    /// <summary>
    /// One line pro Stärke-Änderung (#76): die vorherige Stärke und wohin sie sich bewegte. Die
    /// Historie speichert nur Vorwerte, also ergibt sich der Zielwert jeder Zeile aus dem
    /// Vorwert der nächsten Änderung -- die letzte läuft auf die aktuelle Stärke der Reihe.
    /// </summary>
    public IReadOnlyList<string> EditLines =>
        Edits.Select((e, i) =>
        {
            var next = i + 1 < Edits.Count ? Edits[i + 1] : null;
            int toZugfuehrer = next?.PreviousZugfuehrerCount ?? (ZugfuehrerCount ?? 0);
            int toOfficer = next?.PreviousOfficerCount ?? (OfficerCount ?? 0);
            int toPerson = next?.PreviousPersonnelCount ?? TotalCount;
            int toScba = next?.PreviousScbaCount ?? (ScbaCount ?? 0);
            int fromMannschaft = e.PreviousPersonnelCount - e.PreviousOfficerCount - e.PreviousZugfuehrerCount;
            int toMannschaft = toPerson - toOfficer - toZugfuehrer;
            return $"Stärke {e.PreviousZugfuehrerCount}/{e.PreviousOfficerCount}/{fromMannschaft}/{e.PreviousPersonnelCount}"
                 + $" → {toZugfuehrer}/{toOfficer}/{toMannschaft}/{toPerson}"
                 + $", davon AGT {e.PreviousScbaCount} → {toScba}"
                 + $" — {e.EditedBy}, {EditedAtDisplay(e.EditedAt)}";
        }).ToArray();

    // Asked before the conversion: west of UTC a local time would no longer be the marker.
    private static string EditedAtDisplay(DateTimeOffset at) =>
        Formatting.DayAndTime(UnreadableTime.IsUnreadable(at) ? at : at.ToLocalTime());
}

public sealed partial class ForcesViewModel : ObservableObject, INarrowAware, IEntryForm, IDisposable
{
    private readonly IIncidentSession _session;
    private readonly IClock _clock;
    private readonly Action _onChanged;
    private readonly Action<string, string, Action> _requestConfirm;
    private readonly IReadOnlyList<Vehicle> _masterVehicles;
    private readonly IReadOnlyList<VehicleTypeCode> _vehicleTypeCodes;

    /// <summary>
    /// <paramref name="requestConfirm"/> asks the host to confirm a destructive action before
    /// running it (title, message, then the action to run on confirmation) — mirrors
    /// <c>IncidentWorkspaceViewModel.CloseIncident</c>'s ConfirmDialogViewModel overlay. Defaults
    /// to running the action immediately, so tests that don't care about the confirmation step
    /// don't need to supply one.
    /// </summary>
    public ForcesViewModel(
        IIncidentSession session,
        IClock clock,
        MasterDataSet masterData,
        Action onChanged,
        Action<string, string, Action>? requestConfirm = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(masterData);
        _session = session;
        _clock = clock;
        _onChanged = onChanged;
        _requestConfirm = requestConfirm ?? ((_, _, onConfirmed) => onConfirmed());
        _masterVehicles = masterData.Vehicles;
        _vehicleTypeCodes = masterData.VehicleTypeCodes;
        IsReadOnly = session.IsReadOnly;
        StatusOptions = masterData.UnitStatus;
        Forces = new ObservableCollection<ForceRow>(ByCallSign(session.Incident.Forces).Select(ToRow));
        TotalPersonnel = session.Incident.TotalPersonnel;
        TotalScba = session.Incident.TotalScba;
        RefreshVehicleOptions(); // no longer brigade-filtered (#215) -- populate right away
        _session.Changed += RefreshForces;
    }

    /// <summary>Why the last Abschnitt pick was refused, in German; null when it went through.</summary>
    [ObservableProperty]
    private string? _actionError;

    public void Dispose() => _session.Changed -= RefreshForces;

    // Brings the rows in line with the incident on any change -- this device's edit, or (when
    // joined) another's -- by id and in place rather than Clear()+re-add, which dropped the
    // selected row and the STATUS combo's focus on every change (#294).
    private void RefreshForces()
    {
        RowReconciler.Reconcile(
            Forces,
            ByCallSign(_session.Incident.Forces),
            r => r.Id,
            f => f.Id,
            ToRow,
            (row, f) => row.Update(f, StatusOptions, _session.Incident));

        TotalPersonnel = _session.Incident.TotalPersonnel;
        TotalOfficer = _session.Incident.TotalOfficer;
        TotalZugfuehrer = _session.Incident.TotalZugfuehrer;
        TotalScba = _session.Incident.TotalScba;
        var total = TotalPersonnel;
        TotalStrengthText = $"{TotalZugfuehrer}/{TotalOfficer}/{total - TotalOfficer - TotalZugfuehrer}/{total}";
        RefreshVehicleOptions(); // taken vehicles reappear once their row is gone
        OnPropertyChanged(nameof(IsDuplicateCallSign));
    }

    // Numeric-aware, so "…/2/1" comes before "…/10/1", and case-blind like the duplicate check.
    private static readonly StringComparer CallSignOrder =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    /// <summary>
    /// The list reads by Funkrufname, the name a unit is called by over the radio, not in the order
    /// the units arrived. Only the view sorts: the incident keeps its own order. A unit without a
    /// Funkrufname -- only an older Einsatzdatei can hold one (#220) -- goes last, by Wache.
    /// </summary>
    private static List<Domain.ForceUnit> ByCallSign(IEnumerable<Domain.ForceUnit> forces) =>
        forces
            .OrderBy(f => string.IsNullOrWhiteSpace(f.CallSign))
            .ThenBy(f => f.CallSign?.Trim(), CallSignOrder)
            .ThenBy(f => f.Brigade, CallSignOrder)
            .ToList();

    public bool IsReadOnly { get; }

    /// <summary>
    /// Per-unit status (Alarmiert, Auf Anfahrt, ...) — deliberately not the incident-level status
    /// list, which is a different vocabulary (aufgenommen, übermittelt, ...).
    /// </summary>
    public IReadOnlyList<string> StatusOptions { get; }

    public ObservableCollection<ForceRow> Forces { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalStrengthPrefixText))]
    private int _totalPersonnel;

    /// <summary>Führungskräfte über alle Einheiten (#76) — für die Kopf-Kachel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalStrengthPrefixText))]
    private int _totalOfficer;

    /// <summary>Zugführer über alle Einheiten (#216) — für die Kopf-Kachel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalStrengthPrefixText))]
    private int _totalZugfuehrer;

    [ObservableProperty]
    private int _totalScba;

    /// <summary>Kopf-Kachel im ZF/GF/Mannschaft/Gesamt-Format (#76, #216).</summary>
    [ObservableProperty]
    private string _totalStrengthText = "0/0/0/0";

    /// <summary>
    /// Everything in <see cref="TotalStrengthText"/> up to (and including) the trailing "/" before
    /// Gesamt, split out so the view can render the Gesamt number bold+underlined (#216) — this
    /// codebase has no Run/Inlines idiom to bold part of one TextBlock's text.
    /// </summary>
    public string TotalStrengthPrefixText => $"{TotalZugfuehrer}/{TotalOfficer}/{TotalPersonnel - TotalOfficer - TotalZugfuehrer}/";

    // Quiet until the first press: a tab that opens already scolding teaches nothing.
    private bool _errorsShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewBrigadeError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string _newBrigade = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewCallSignError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private string? _newCallSign;

    /// <summary>Nullable: an empty field means 0 and keeps the placeholder visible.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewStrengthError))]
    [NotifyPropertyChangedFor(nameof(NewScbaCountError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int? _newZugfuehrerCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewStrengthError))]
    [NotifyPropertyChangedFor(nameof(NewScbaCountError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int? _newOfficerCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewStrengthError))]
    [NotifyPropertyChangedFor(nameof(NewScbaCountError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int? _newMannschaftCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewScbaCountError))]
    [NotifyPropertyChangedFor(nameof(ErrorSummary))]
    private int? _newScbaCount;

    [ObservableProperty]
    private string? _newStatus;

    [ObservableProperty]
    private string? _newNotes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVehicleSelected))]
    [NotifyPropertyChangedFor(nameof(SelectedVehicleOption))]
    private Vehicle? _selectedVehicle;

    /// <summary>
    /// What is typed into the FAHRZEUG box (#967), or the picked Fahrzeug's text. Text that matches
    /// no Stammdaten vehicle selects nothing and fills nothing in, so a Fremdwehr is typed into
    /// FEUERWEHR and FUNKRUFNAME as before; it is dropped with the form.
    /// </summary>
    [ObservableProperty]
    private string? _vehicleText;

    /// <summary>
    /// The FAHRZEUG box's selection, as the row it shows. The box drops it as soon as its text no
    /// longer names that row -- typed over, or the list closed with Esc -- and that drops what the
    /// pick filled in as well, so the unlocked fields keep no other vehicle's identity. The text
    /// being typed stays.
    /// </summary>
    public VehicleOption? SelectedVehicleOption
    {
        get => SelectedVehicle is { } vehicle ? VehicleOptions.FirstOrDefault(o => o.Vehicle == vehicle) : null;
        set
        {
            if (value is not null)
            {
                SelectedVehicle = value.Vehicle;
            }
            else if (SelectedVehicle is not null)
            {
                DropVehiclePreset();
            }
        }
    }

    /// <summary>
    /// The form's Fahrzeugtyp picker: none first, then the catalogue (#886), plus the picked
    /// Fahrzeug's type when the Stammdaten name one the catalogue lacks.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<string> _newVehicleTypeOptions = VehicleTypeChoices.For(null);

    /// <summary>
    /// The Fahrzeugtyp the new unit's taktisches Zeichen shows (#886). A picked Fahrzeug fills it
    /// in from the Stammdaten; a unit typed in by hand gets it here.
    /// </summary>
    [ObservableProperty]
    private string? _newVehicleType = VehicleTypeChoices.None;

    /// <summary>
    /// Drives the view's readonly lock on Feuerwehr/Funkrufname: once a vehicle derived them, they
    /// must not silently drift from the Stammdaten vehicle the row represents. Personnel counts
    /// stay editable regardless -- the real crew can differ from the vehicle's nominal seats.
    /// </summary>
    public bool IsVehicleSelected => SelectedVehicle is not null;

    /// <summary>Drops back to blank manual entry (e.g. a wrong pick, or a Fremdwehr unit with no
    /// matching vehicle): everything the pick derived -- Feuerwehr, Funkrufname, Stärke, AGT -- goes
    /// with it, and so does the FAHRZEUG box's text, so no stale vehicle identity is left in the unlocked
    /// fields. Status and Notizen stay, since a pick never sets them.</summary>
    [RelayCommand]
    private void ClearVehicle()
    {
        DropVehiclePreset();
        VehicleText = null;
    }

    private void DropVehiclePreset()
    {
        // Lives here, not in OnSelectedVehicleChanged(null): that also fires on a hand-typed
        // Feuerwehr and after AddForce, neither of which may wipe a Funkrufname being typed.
        SelectedVehicle = null;
        NewBrigade = string.Empty;
        NewCallSign = null;
        ResetNewVehicleType();
        NewZugfuehrerCount = null;
        NewOfficerCount = null;
        NewMannschaftCount = null;
        NewScbaCount = null;
        ShowErrors(false); // the blanked form must not read as a fresh complaint
    }

    private void ResetNewVehicleType()
    {
        NewVehicleType = VehicleTypeChoices.None;
        NewVehicleTypeOptions = VehicleTypeChoices.For(null);
    }

    // Set while OnSelectedVehicleChanged derives NewBrigade from the picked vehicle (#215), so the
    // resulting OnNewBrigadeChanged does not immediately clear the very selection that caused it.
    private bool _applyingVehiclePreset;

    partial void OnNewBrigadeChanged(string value)
    {
        if (!_applyingVehiclePreset)
        {
            // A manual edit no longer matches whatever vehicle (if any) was picked -- clear it
            // rather than leave the dropdown showing a vehicle from a different Wache.
            SelectedVehicle = null;
        }
    }

    /// <summary>
    /// Fahrzeuge aller Wachen (#215): picking one derives Feuerwehr, so there is no need to type
    /// it first. Ein bereits aufgenommenes Fahrzeug wird nicht noch einmal angeboten (#76
    /// follow-up) — sein Funkrufname ist vergeben, bis seine Zeile entfernt wird. DistinctBy
    /// schützt zusätzlich vor Duplikaten in Altdaten. Sorted by Wache, then Funkrufname, numbers
    /// by value, so "FFB 2/44/1" comes before "FFB 10/44/1"; the Stammdaten keep their own order.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<VehicleOption> _vehicleOptions = Array.Empty<VehicleOption>();

    private void RefreshVehicleOptions()
    {
        var taken = Forces
            .Select(r => r.CallSign?.Trim())
            .Where(cs => !string.IsNullOrEmpty(cs))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        VehicleOptions = _masterVehicles
            .DistinctBy(v => v.CallSign, StringComparer.OrdinalIgnoreCase)
            .Where(v => !taken.Contains(v.CallSign.Trim()))
            .OrderBy(v => v.Wache.Trim(), CallSignOrder)
            .ThenBy(v => v.CallSign.Trim(), CallSignOrder)
            .Select(v => new VehicleOption(v))
            .ToArray();
    }

    /// <summary>
    /// Der Freitext im Funkrufname-Feld kann trotzdem einen vergebenen Namen treffen (etwa bei
    /// Fremdwehren ohne Stammdaten) — dann verweigert das Flag die Aufnahme, statt dass der
    /// Domain-Aufruf später ins Leere läuft. Leere Rufnamen zählen nie als Duplikat: das Dock
    /// erzeugt seit #220 keine mehr, aber eine ältere Einsatzdatei, ein Snapshot oder ein
    /// verbundenes Gerät auf älterem Stand kann eine solche Zeile mitbringen.
    /// </summary>
    public bool IsDuplicateCallSign =>
        !string.IsNullOrWhiteSpace(NewCallSign)
        && Forces.Any(r => string.Equals(r.CallSign?.Trim(), NewCallSign!.Trim(), StringComparison.OrdinalIgnoreCase));

    partial void OnNewCallSignChanged(string? value)
    {
        OnPropertyChanged(nameof(IsDuplicateCallSign));
    }

    partial void OnSelectedVehicleChanged(Vehicle? value)
    {
        if (value is null)
            return; // also fires when the form resets -- must not re-prefill then

        _applyingVehiclePreset = true;
        NewBrigade = value.Wache; // derive Feuerwehr from the picked vehicle (#215)
        _applyingVehiclePreset = false;

        NewCallSign = value.CallSign;

        // Options first, so a type the catalogue lacks already has an entry to select.
        var preset = VehiclePreset.Of(value, _vehicleTypeCodes);
        NewVehicleTypeOptions = VehicleTypeChoices.For(preset.VehicleType);
        NewVehicleType = VehicleTypeChoices.Of(preset.VehicleType);

        NewZugfuehrerCount = preset.Zugfuehrer;
        NewOfficerCount = preset.Officers;
        NewMannschaftCount = preset.Mannschaft;
        NewScbaCount = 0;
    }

    /// <summary>
    /// Every active message on one line beneath the fields row, or null while there is nothing to
    /// say (#412). The dock cannot carry a message under each field: its fields sit in a horizontal
    /// StackPanel, which measures children at infinite width, so a message never wraps and instead
    /// makes its field as wide as the text -- which pushed HINZUFÜGEN clean off the right edge.
    /// The fields themselves say <em>which</em> by turning red; this line says what is needed.
    /// </summary>
    public string? ErrorSummary => ValidationMessages.Summarize(
        NewBrigadeError, NewCallSignError, NewStrengthError, NewScbaCountError);

    // Only the read-only rule gates the button. Every input rule below answers on the press
    // instead, because a grey button names none of them (#412).
    private bool CanAddForce => !IsReadOnly;

    /// <inheritdoc />
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowComposer))]
    [NotifyPropertyChangedFor(nameof(ShowComposerButton))]
    private bool _isNarrow;

    /// <summary>
    /// Whether the narrow layout's add-unit form is open. Nine fields across ~1070px is the widest
    /// dock in the app; a phone stacks them and only while an Einheit is actually being added.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowComposer))]
    [NotifyPropertyChangedFor(nameof(ShowComposerButton))]
    private bool _isComposerOpen;

    /// <summary>Whether the dock is on screen: always when wide, only while composing on a phone.</summary>
    public bool ShowComposer => !IsNarrow || IsComposerOpen;

    /// <summary>The phone's "add a unit" affordance, shown exactly when the dock is not.</summary>
    public bool ShowComposerButton => IsNarrow && !IsComposerOpen;

    [RelayCommand(CanExecute = nameof(CanAddForce))]
    private void OpenComposer() => IsComposerOpen = true;

    [RelayCommand]
    private void CloseComposer()
    {
        IsComposerOpen = false;
        ShowErrors(false); // a dismissed form must not reopen still complaining
    }

    // Lifted comparisons throughout: null >= 0 is false, so every operand coalesces first.
    private int Zugfuehrer => NewZugfuehrerCount ?? 0;

    private int Officers => NewOfficerCount ?? 0;

    private int Mannschaft => NewMannschaftCount ?? 0;

    private int Scba => NewScbaCount ?? 0;

    private int Strength => Zugfuehrer + Officers + Mannschaft;

    /// <summary>Whether the Wache is still missing, once the operator has asked (#412).</summary>
    public string? NewBrigadeError =>
        _errorsShown && string.IsNullOrWhiteSpace(NewBrigade) ? ValidationMessages.BrigadeRequired : null;

    /// <summary>
    /// Whether the Funkrufname is still missing, once the operator has asked. Together with
    /// <see cref="NewBrigadeError"/> this is the identity rule #220 asked for: a Kraft is either a
    /// Fahrzeug out of the Stammdaten, or a Wache and a Funkrufname typed by hand. A unit nobody
    /// can call is not a unit.
    /// <para>
    /// The Fahrzeug branch needs no check of its own: picking one derives both fields and the view
    /// locks them while it is selected, so a satisfied dropdown is already a satisfied pair.
    /// </para>
    /// </summary>
    public string? NewCallSignError =>
        _errorsShown && string.IsNullOrWhiteSpace(NewCallSign) ? ValidationMessages.CallSignRequired : null;

    /// <summary>
    /// What is wrong with the three Stärke boxes, once the operator has asked. A row with a Wache
    /// but nobody counted reports nothing and is almost always a stray click (#220).
    /// </summary>
    public string? NewStrengthError
    {
        get
        {
            if (!_errorsShown)
            {
                return null;
            }

            if (Zugfuehrer < 0 || Officers < 0 || Mannschaft < 0)
            {
                return ValidationMessages.NegativeStrength;
            }

            return Strength == 0 ? ValidationMessages.NoPersonnel : null;
        }
    }

    /// <summary>
    /// What is wrong with the AGT count, once asked. Mirrors the domain rule, so an over-count is
    /// explained here instead of throwing on the click.
    /// </summary>
    public string? NewScbaCountError
    {
        get
        {
            if (!_errorsShown)
            {
                return null;
            }

            if (Scba < 0)
            {
                return ValidationMessages.NegativeStrength;
            }

            // An AGT count over a Stärke that is itself missing is the same fault reported twice;
            // say what is wrong, not what follows from it.
            if (NewStrengthError is not null)
            {
                return null;
            }

            return Scba > Strength ? ValidationMessages.ScbaExceedsStrength : null;
        }
    }

    /// <inheritdoc />
    public event EventHandler<EntrySubmittedEventArgs>? EntrySubmitted;

    [RelayCommand(CanExecute = nameof(CanAddForce))]
    private void AddForce()
    {
        if (!Validate())
        {
            EntrySubmitted?.Invoke(this, EntrySubmittedEventArgs.Rejected);
            return;
        }

        _session.AddForceUnit(
            NewBrigade,
            (NewZugfuehrerCount ?? 0) + (NewOfficerCount ?? 0) + (NewMannschaftCount ?? 0),
            NewCallSign,
            NewStatus,
            NewNotes,
            NewScbaCount ?? 0,
            NewOfficerCount ?? 0,
            NewZugfuehrerCount ?? 0,
            VehicleTypeChoices.ToStored(NewVehicleType)); // Changed → RefreshForces; the Fahrzeugtyp is copied, never looked up again (#337)

        // FEUERWEHR is sticky (#540): several vehicles of one Feuerwehr usually arrive together, so
        // it stays, and the view selects it on the way past. The vehicle goes -- it is taken now --
        // and that frees FEUERWEHR and FUNKRUFNAME for typing again.
        SelectedVehicle = null;
        VehicleText = null;
        NewCallSign = null;
        NewZugfuehrerCount = null;
        NewOfficerCount = null;
        NewMannschaftCount = null;
        NewScbaCount = null;
        ResetNewVehicleType();
        NewStatus = null;
        NewNotes = null;
        ShowErrors(false); // the cleared form must not read as a fresh complaint

        // Reached only on success — Validate() returns early otherwise — so this is where the
        // phone's form closes and gives the list back.
        IsComposerOpen = false;
        _onChanged();
        EntrySubmitted?.Invoke(this, EntrySubmittedEventArgs.Succeeded);
    }

    /// <summary>
    /// Turns the field messages on and reports whether the row may be added. The duplicate
    /// Funkrufname is deliberately not among them: <see cref="IsDuplicateCallSign"/> already drives
    /// a live hint under the form, and saying it twice in two colours explains nothing extra.
    /// </summary>
    private bool Validate()
    {
        ShowErrors(true);
        return NewBrigadeError is null
               && NewCallSignError is null
               && NewStrengthError is null
               && NewScbaCountError is null
               && !IsDuplicateCallSign;
    }

    private void ShowErrors(bool shown)
    {
        _errorsShown = shown;
        OnPropertyChanged(nameof(NewBrigadeError));
        OnPropertyChanged(nameof(NewCallSignError));
        OnPropertyChanged(nameof(NewStrengthError));
        OnPropertyChanged(nameof(NewScbaCountError));
        OnPropertyChanged(nameof(ErrorSummary));
    }

    // A kept row keeps the callbacks it was built with. They read only f.Id, f.Brigade and
    // f.CallSign, which no session operation changes, so a stale f is harmless here.
    private ForceRow ToRow(Domain.ForceUnit f) =>
        new(
            f,
            StatusOptions,
            IsReadOnly,
            (status, notes) =>
            {
                _session.UpdateForceUnit(f.Id, status, notes);
                _onChanged();
            },
            (zugfuehrer, officer, mannschaft, scba) =>
            {
                _session.UpdateForceStrength(f.Id, officer, zugfuehrer + officer + mannschaft, scba, zugfuehrer);
                _onChanged();
            },
            () =>
            {
                // Irreversible during a live Einsatz, same as closing it — confirm first (#UX).
                var label = string.IsNullOrWhiteSpace(f.CallSign) ? f.Brigade : $"{f.Brigade} {f.CallSign}";
                _requestConfirm(
                    "Kraft entfernen?",
                    $"„{label}“ aus der Kräfteübersicht entfernen. Fortfahren?",
                    () =>
                    {
                        _session.RemoveForceUnit(f.Id); // Changed → RefreshForces drops the row
                        _onChanged();
                    });
            },
            _session.Incident,
            nodeId =>
            {
                ActionError = null;
                try
                {
                    UnitPlacement.Move(_session, StatusOptions, f.Id, nodeId);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
                {
                    // A peer got there first (the Abschnitt was dissolved a moment ago): say so, leave the list as is.
                    ActionError = DomainRefusal.Message(ex);
                    return;
                }

                _onChanged();
            },
            vehicleType =>
            {
                _session.SetForceUnitVehicleType(f.Id, vehicleType); // Changed → RefreshForces
                _onChanged();
            });
}
