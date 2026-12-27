using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LageBuch.AppLogic.Services;
using LageBuch.Domain.Leadership;
using LageBuch.Persistence.MasterData;
using LageBuch.Sync;

namespace LageBuch.AppLogic.ViewModels;

/// <summary>
/// The Führung board's one form: forms a Bereitstellung, Abschnitt, Unterabschnitt or partner
/// Einsatzleitung with all its details, edits an existing node, or edits the Einsatzleitung
/// Feuerwehr's own post (Standort, Führungsfahrzeug, Rufname, Telefon, TMO and DMO Funkgruppen). Buffered until the primary button,
/// with the Einsatzdaten dialog's contract: a discard question on ABBRECHEN after typing (#652) and
/// <see cref="Closed"/> on every outcome so the host clears the overlay.
/// </summary>
/// <remarks>
/// The Domain is the last guard for lengths and names; this dialog pre-checks what it refuses (a blank
/// or taken name, a node or an Unterabschnitt's Abschnitt a peer dissolved meanwhile) so the
/// Lagebuchführer sees a field error rather than an exception. The caps are enforced as
/// <c>MaxLength</c> in the view.
/// </remarks>
public sealed partial class CommandNodeDialogViewModel : ObservableObject
{
    private enum Mode
    {
        Create,
        Edit,
        Post,
    }

    private readonly IIncidentSession _session;
    private readonly Action? _onChanged;
    private readonly Mode _mode;
    private readonly CommandNodeKind _kind;
    private readonly Guid? _parentId;
    private readonly Guid? _nodeId;

    // What the fields held when the dialog opened, in the form they would be saved: HasChanges is
    // "did the Lagebuchführer type anything", so a peer's edit to the node meanwhile, or a
    // Funkgruppe the record spells off-catalogue, must not read as one.
    private Fields _seeded;

    // Where the node stood when the dialog opened (its Abschnitt, and the sibling after it), and
    // where LIEGT IN and EINORDNEN VOR now put it. Edit mode only.
    private (Guid? Parent, Guid? Before) _seededPlace;
    private Guid? _placeParentId;
    private Guid? _placeBeforeId;

    // The Einsatzleitung is called by its Führungsfahrzeug until someone says otherwise: while the
    // post's RUFNAME is empty and untyped, it follows the Fahrzeug field. Post mode only.
    private bool _rufnameFollowsFahrzeug;
    private bool _fillingRufname;

    private CommandNodeDialogViewModel(
        IIncidentSession session,
        MasterDataSet masterData,
        Mode mode,
        CommandNodeKind kind,
        Guid? parentId,
        Guid? nodeId,
        string name,
        Funkgruppen funkgruppen,
        Action? onChanged)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(masterData);
        _session = session;
        _onChanged = onChanged;
        _mode = mode;
        _kind = kind;
        _parentId = parentId;
        _nodeId = nodeId;
        _name = name;

        FahrzeugOptions = FahrzeugeOf(session, masterData);

        // Favourites first, then alphabetical (#833) -- sorted here rather than trusted from the store,
        // since a joined client's Stammdaten come from the host's export. The field already says TMO
        // or DMO, so its suggestions leave the kind off: "FW_MUSTER (KW: 1000)".
        TmoOptions = OptionsOf(masterData.TalkGroups.Where(g => g.Kind == TalkGroupKind.Tmo), g => g.Label);
        DmoOptions = OptionsOf(masterData.TalkGroups.Where(g => g.Kind == TalkGroupKind.Dmo), g => g.Label);
        TmoSlots = Slots("TMO", funkgruppen.Tmo, TmoOptions);
        DmoSlots = Slots("DMO", funkgruppen.Dmo, DmoOptions);
    }

    public event EventHandler? Closed;

    /// <summary>The name of the node this dialog formed; null while it has not, or when it was cancelled.</summary>
    public string? CreatedName { get; private set; }

    /// <summary>The LIEGT IN entry for "no Abschnitt above it".</summary>
    public const string OwnAbschnittLabel = "— eigenständiger Abschnitt —";

    /// <summary>The EINORDNEN VOR entry for "after every sibling".</summary>
    public const string AtEndLabel = "— am Ende —";

    /// <summary>
    /// The Funkrufnamen offered for the Führungsfahrzeug (#829): the Einsatz's own Kräfte first, then
    /// the Stammdaten's vehicles. Suggestions only; a vehicle on neither list is typed in.
    /// </summary>
    public IReadOnlyList<string> FahrzeugOptions { get; }

    /// <summary>The Stammdaten's TMO Funkgruppen without their kind, offered on every TMO field.</summary>
    public IReadOnlyList<FunkgruppeOption> TmoOptions { get; }

    /// <summary>The Stammdaten's DMO Funkgruppen without their kind, offered on every DMO field.</summary>
    public IReadOnlyList<FunkgruppeOption> DmoOptions { get; }

    /// <summary>
    /// The TMO fields of every Führungsstelle (#828, #878): at least one, at most
    /// <see cref="Funkgruppen.MaxPerKind"/>.
    /// </summary>
    public ObservableCollection<FunkgruppeSlot> TmoSlots { get; }

    /// <summary>The DMO fields of every Führungsstelle: at least one, at most <see cref="Funkgruppen.MaxPerKind"/>.</summary>
    public ObservableCollection<FunkgruppeSlot> DmoSlots { get; }

    public string Title { get; private init; } = string.Empty;

    /// <summary>The label of the primary button.</summary>
    public string PrimaryText { get; private init; } = "SPEICHERN";

    /// <summary>False when editing the Einsatzleitung's own post: it has no name.</summary>
    public bool ShowName => _mode != Mode.Post;

    /// <summary>False when editing the Einsatzleitung's own post: it has no Auftrag.</summary>
    public bool ShowAuftrag => _mode != Mode.Post;

    /// <summary>LIEGT IN: an existing Abschnitt or Unterabschnitt can change level or Abschnitt.</summary>
    public bool ShowParent => _mode == Mode.Edit && _kind is CommandNodeKind.Abschnitt or CommandNodeKind.Unterabschnitt;

    /// <summary>EINORDNEN VOR: an existing node of the sheet can change its place; a partner cannot.</summary>
    public bool ShowPosition => _mode == Mode.Edit && _kind != CommandNodeKind.Partner;

    /// <summary>LIEGT IN's entries: <see cref="OwnAbschnittLabel"/>, then every other live Abschnitt.</summary>
    public IReadOnlyList<NodeChoice> ParentChoices { get; private set; } = [];

    /// <summary>What a closed LIEGT IN says.</summary>
    public string ParentLabel => Label(ParentChoices, OwnAbschnittLabel);

    /// <summary>Why the node cannot go into an Abschnitt, in German; null when it can.</summary>
    public string? ParentHint { get; private set; }

    /// <summary>EINORDNEN VOR's entries: the node's siblings at the chosen place, then <see cref="AtEndLabel"/>.</summary>
    public IReadOnlyList<NodeChoice> PositionChoices { get; private set; } = [];

    /// <summary>What a closed EINORDNEN VOR says.</summary>
    public string PositionLabel => Label(PositionChoices, AtEndLabel);

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string? _auftrag;

    [ObservableProperty]
    private string? _standort;

    /// <summary>The Funkrufname of the vehicle the Führungsstelle is led from, e.g. "FFB 1/12/1".</summary>
    [ObservableProperty]
    private string? _fuehrungsfahrzeug;

    [ObservableProperty]
    private string? _rufname;

    [ObservableProperty]
    private string? _telefon;

    /// <summary>Why the Name cannot be used, in German; null when it can.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string? _nameError;

    /// <summary>Why the last save was refused, in German; null otherwise.</summary>
    [ObservableProperty]
    private string? _saveError;

    /// <summary>Set while ABBRECHEN asks whether typed details may go (#652); SPEICHERN waits for the answer.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isDiscardConfirmOpen;

    /// <summary>Opens the dialog to form a node of <paramref name="kind"/> (under <paramref name="parentId"/> for an Unterabschnitt).</summary>
    public static CommandNodeDialogViewModel ForCreate(
        IIncidentSession session,
        MasterDataSet masterData,
        CommandNodeKind kind,
        Guid? parentId,
        string suggestedName,
        Action? onChanged = null) =>
        new CommandNodeDialogViewModel(
            session, masterData, Mode.Create, kind, parentId, null, suggestedName ?? string.Empty, Funkgruppen.Empty, onChanged)
        {
            Title = kind switch
            {
                CommandNodeKind.Unterabschnitt => "Unterabschnitt bilden",
                CommandNodeKind.Bereitstellung => "Bereitstellung einrichten",
                CommandNodeKind.Partner => "Einsatzleitung eintragen",
                _ => "Abschnitt bilden",
            },
            PrimaryText = kind switch
            {
                CommandNodeKind.Partner => "EINTRAGEN",
                CommandNodeKind.Bereitstellung => "EINRICHTEN",
                _ => "BILDEN",
            },
        }.Seeded();

    /// <summary>Opens the dialog on an existing node; a node that is gone shows an error on save instead of throwing.</summary>
    public static CommandNodeDialogViewModel ForEdit(
        IIncidentSession session, MasterDataSet masterData, Guid nodeId, Action? onChanged = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var node = session.Incident.CommandNodes.FirstOrDefault(n => n.Id == nodeId);
        var kind = node?.Kind ?? CommandNodeKind.Abschnitt;
        return new CommandNodeDialogViewModel(
            session, masterData, Mode.Edit, kind, node?.ParentId, nodeId, node?.Name ?? string.Empty, node?.Funkgruppen ?? Funkgruppen.Empty, onChanged)
        {
            Title = $"{CommandNodeKindLabels.Of(kind)} bearbeiten",
            Auftrag = node?.Auftrag,
            Standort = node?.Standort,
            Fuehrungsfahrzeug = node?.Fuehrungsfahrzeug,
            Rufname = node?.Rufname,
            Telefon = node?.Telefon,
        }.Seeded().SeededPlace();
    }

    /// <summary>Opens the dialog on the Einsatzleitung Feuerwehr's own post.</summary>
    public static CommandNodeDialogViewModel ForPost(
        IIncidentSession session, MasterDataSet masterData, Action? onChanged = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var post = session.Incident.LeadershipPost;
        return new CommandNodeDialogViewModel(
            session, masterData, Mode.Post, CommandNodeKind.Abschnitt, null, null, string.Empty, post.Funkgruppen, onChanged)
        {
            Title = "Einsatzleitung Feuerwehr",
            Standort = post.Standort,
            Fuehrungsfahrzeug = post.Fuehrungsfahrzeug,
            Rufname = post.Rufname,
            Telefon = post.Telefon,
        }.Seeded();
    }

    /// <summary>
    /// Whether any field differs from what the dialog opened with. Deliberately not compared with the
    /// live record: a peer's edit meanwhile is not something typed here, and must neither ask the
    /// discard question nor be overwritten by an untouched save.
    /// </summary>
    public bool HasChanges => Current() != _seeded || PlaceChanged;

    private bool PlaceChanged => (_placeParentId, _placeBeforeId) != _seededPlace;

    // The Abschnitt the name has to be free in: where LIEGT IN puts the node when editing it.
    private Guid? TargetParentId => _mode == Mode.Edit ? _placeParentId : _parentId;

    private bool CanSave => !_session.IsReadOnly && !IsDiscardConfirmOpen && NameError is null;

    private CommandNode? LiveNode =>
        _session.Incident.CommandNodes.FirstOrDefault(n => n.Id == _nodeId && n.IsLive);

    private Funkgruppen FunkgruppenToSave =>
        InCatalogueSpelling(TmoSlots.Select(s => s.Text), DmoSlots.Select(s => s.Text));

    private bool CanAddTmo => TmoSlots.Count < Funkgruppen.MaxPerKind;

    private bool CanAddDmo => DmoSlots.Count < Funkgruppen.MaxPerKind;

    /// <summary>"+ TMO": one more TMO field, up to <see cref="Funkgruppen.MaxPerKind"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanAddTmo))]
    private void AddTmo() => AddSlot(TmoSlots, AddTmoCommand);

    /// <summary>"+ DMO": one more DMO field, up to <see cref="Funkgruppen.MaxPerKind"/>.</summary>
    [RelayCommand(CanExecute = nameof(CanAddDmo))]
    private void AddDmo() => AddSlot(DmoSlots, AddDmoCommand);

    // The units already on the Einsatz are where a Führungsfahrzeug usually comes from, so they lead;
    // a roster person's Funkrufname is no vehicle and stays out.
    private static IReadOnlyList<string> FahrzeugeOf(IIncidentSession session, MasterDataSet masterData) =>
        [
            .. session.Incident.Forces.Select(u => u.CallSign ?? string.Empty)
                .Concat(masterData.Vehicles.Select(v => v.CallSign))
                .Select(c => c.Trim())
                .Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

    // Each group with its Notiz, so the picker can say what a group is for; a blank Notiz is none.
    private static IReadOnlyList<FunkgruppeOption> OptionsOf(IEnumerable<TalkGroup> groups, Func<TalkGroup, string> text) =>
        [
            .. TalkGroup.FavouritesFirst(groups, text)
                .Select(g => new FunkgruppeOption(text(g), string.IsNullOrWhiteSpace(g.Note) ? null : g.Note.Trim())),
        ];

    private static string[] TextsOf(IReadOnlyList<FunkgruppeOption> options) => [.. options.Select(o => o.Text)];

    // One field per recorded group, and an empty one when there are none: every Führungsstelle
    // offers at least one of each (#828, #878), and saving it empty is still allowed.
    private ObservableCollection<FunkgruppeSlot> Slots(string kind, IReadOnlyList<string> groups, IReadOnlyList<FunkgruppeOption> options)
    {
        var slots = new ObservableCollection<FunkgruppeSlot>();
        foreach (var group in groups)
        {
            slots.Add(NewSlot(kind, group, options, slots));
        }

        if (slots.Count == 0)
        {
            slots.Add(NewSlot(kind, null, options, slots));
        }

        return slots;
    }

    private FunkgruppeSlot NewSlot(
        string kind, string? text, IReadOnlyList<FunkgruppeOption> options, ObservableCollection<FunkgruppeSlot> slots) =>
        new(kind, text, options, s => RemoveSlot(slots, s), () => slots.Count > 1);

    private void AddSlot(ObservableCollection<FunkgruppeSlot> slots, IRelayCommand add)
    {
        var first = slots[0];
        slots.Add(NewSlot(first.Kind, null, first.Options, slots));
        Refresh(slots, add);
    }

    private void RemoveSlot(ObservableCollection<FunkgruppeSlot> slots, FunkgruppeSlot slot)
    {
        if (slots.Count > 1)
        {
            slots.Remove(slot);
        }

        Refresh(slots, ReferenceEquals(slots, TmoSlots) ? AddTmoCommand : AddDmoCommand);
    }

    private static void Refresh(ObservableCollection<FunkgruppeSlot> slots, IRelayCommand add)
    {
        foreach (var s in slots)
        {
            s.Refresh();
        }

        add.NotifyCanExecuteChanged();
    }

    // Each entry in the catalogue's own spelling, as the single field is; blanks and repeats drop out.
    private Funkgruppen InCatalogueSpelling(IEnumerable<string?> tmo, IEnumerable<string?> dmo) =>
        Funkgruppen.FromRecord(
            tmo.Select(t => StammdatenCatalogue.Normalize(t, TextsOf(TmoOptions))),
            dmo.Select(d => StammdatenCatalogue.Normalize(d, TextsOf(DmoOptions))));

    partial void OnNameChanged(string value) => NameError = ValidateName();

    partial void OnFuehrungsfahrzeugChanged(string? value)
    {
        if (!_rufnameFollowsFahrzeug)
        {
            return;
        }

        _fillingRufname = true;
        Rufname = Normalize(StammdatenCatalogue.Normalize(value, FahrzeugOptions));
        _fillingRufname = false;
    }

    // A Rufname typed here stops the following; clearing it again starts it anew.
    partial void OnRufnameChanged(string? value)
    {
        if (!_fillingRufname)
        {
            _rufnameFollowsFahrzeug = _mode == Mode.Post && Normalize(value) is null;
        }
    }

    private string? ValidateName()
    {
        if (!ShowName)
        {
            return null;
        }

        var name = Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return "Name fehlt.";
        }

        var taken = _session.Incident.CommandNodes.Any(n =>
            n.IsLive && n.Id != _nodeId && n.ParentId == TargetParentId
            && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
        return taken ? "Name ist bereits vergeben." : null;
    }

    private Fields Current() =>
        new(
            Name?.Trim() ?? string.Empty,
            Normalize(Auftrag),
            Normalize(Standort),
            Normalize(Rufname),
            Normalize(Telefon),
            FunkgruppenToSave,
            Normalize(StammdatenCatalogue.Normalize(Fuehrungsfahrzeug, FahrzeugOptions)));

    private CommandNodeDialogViewModel Seeded()
    {
        _seeded = Current();
        _rufnameFollowsFahrzeug = _mode == Mode.Post && _seeded.Rufname is null;
        return this;
    }

    // Starts LIEGT IN and EINORDNEN VOR where the node stands: its Abschnitt, and the next live
    // sibling after it (none when it is the last).
    private CommandNodeDialogViewModel SeededPlace()
    {
        if (LiveNode is { } node)
        {
            var nodes = _session.Incident.CommandNodes;
            var index = nodes.ToList().FindIndex(n => n.Id == node.Id);
            _placeParentId = node.ParentId;
            _placeBeforeId = nodes.Skip(index + 1)
                .FirstOrDefault(n => n.IsLive && CommandNodeMoves.IsSiblingAt(n, node.ParentId))?.Id;
        }

        _seededPlace = (_placeParentId, _placeBeforeId);
        RebuildPlaceChoices();
        return this;
    }

    private void SelectParent(Guid? parentId)
    {
        _placeParentId = parentId;

        // Back in its own Abschnitt the node keeps its old place; anywhere else it starts at the end.
        _placeBeforeId = parentId == _seededPlace.Parent ? _seededPlace.Before : null;
        NameError = ValidateName();
        RebuildPlaceChoices();
    }

    private void SelectBefore(Guid? beforeId)
    {
        _placeBeforeId = beforeId;
        RebuildPlaceChoices();
    }

    private void RebuildPlaceChoices()
    {
        if (!ShowPosition)
        {
            return;
        }

        var nodes = _session.Incident.CommandNodes;
        if (ShowParent)
        {
            var parents = new List<NodeChoice> { Choice(null, OwnAbschnittLabel, _placeParentId is null, SelectParent) };

            // Two levels only: an Abschnitt that still leads Unterabschnitte cannot become one.
            ParentHint = nodes.Any(n => n.IsLive && n.ParentId == _nodeId) ? "Erst die Unterabschnitte verschieben." : null;
            if (ParentHint is null)
            {
                parents.AddRange(nodes
                    .Where(n => n.IsLive && n.Kind == CommandNodeKind.Abschnitt && n.Id != _nodeId)
                    .Select(n => Choice(n.Id, n.Name, n.Id == _placeParentId, SelectParent)));
            }

            ParentChoices = parents;
        }

        PositionChoices =
        [
            .. nodes
                .Where(n => n.IsLive && n.Id != _nodeId && CommandNodeMoves.IsSiblingAt(n, _placeParentId))
                .Select(n => Choice(n.Id, n.Name, n.Id == _placeBeforeId, SelectBefore)),
            Choice(null, AtEndLabel, _placeBeforeId is null, SelectBefore),
        ];

        OnPropertyChanged(nameof(ParentChoices));
        OnPropertyChanged(nameof(ParentLabel));
        OnPropertyChanged(nameof(ParentHint));
        OnPropertyChanged(nameof(PositionChoices));
        OnPropertyChanged(nameof(PositionLabel));
    }

    private static NodeChoice Choice(Guid? nodeId, string label, bool isCurrent, Action<Guid?> onSelect) =>
        new(nodeId, label, isCurrent, new RelayCommand(() => onSelect(nodeId)));

    private static string Label(IReadOnlyList<NodeChoice> choices, string none) =>
        choices.FirstOrDefault(c => c.IsCurrent)?.Label ?? none;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        SaveError = null;
        NameError = ValidateName();
        if (NameError is not null)
        {
            return;
        }

        try
        {
            if (!Apply())
            {
                return;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            SaveError = DomainRefusal.Message(ex);
            return;
        }

        Closed?.Invoke(this, EventArgs.Empty);
    }

    // Returns false when the save was refused with SaveError set; true when it went through or had
    // nothing to write.
    private bool Apply()
    {
        var typed = Current();
        switch (_mode)
        {
            case Mode.Create:
                if (ParentIsGone())
                {
                    SaveError = "Dieser Abschnitt wurde inzwischen aufgelöst.";
                    return false;
                }

                _session.AddCommandNode(
                    _kind,
                    typed.Name,
                    _parentId,
                    typed.Auftrag,
                    typed.Standort,
                    null,
                    typed.Rufname,
                    typed.Telefon,
                    typed.Funkgruppen,
                    typed.Fuehrungsfahrzeug);
                CreatedName = typed.Name.Trim();
                _onChanged?.Invoke();
                return true;
            case Mode.Edit:
                if (LiveNode is not { } node)
                {
                    SaveError = "Dieser Abschnitt wurde inzwischen aufgelöst.";
                    return false;
                }

                if (typed != _seeded)
                {
                    var save = Merge(
                        typed,
                        Seen(node.Name, node.Auftrag, node.Standort, node.Rufname, node.Telefon, node.Funkgruppen, node.Fuehrungsfahrzeug));
                    _session.UpdateCommandNode(
                        node.Id,
                        save.Name,
                        save.Auftrag,
                        save.Standort,
                        null,
                        save.Rufname,
                        save.Telefon,
                        save.Funkgruppen,
                        save.Fuehrungsfahrzeug);
                    _onChanged?.Invoke();
                }

                // After the details, so a refused move (a peer formed an Unterabschnitt under it
                // meanwhile) still keeps what was typed; the reason shows and the dialog stays open.
                if (PlaceChanged)
                {
                    _session.MoveCommandNode(node.Id, _placeParentId, _placeBeforeId);
                    _onChanged?.Invoke();
                }

                return true;
            default:
                if (HasChanges)
                {
                    var post = _session.Incident.LeadershipPost;
                    var live = Seen(string.Empty, null, post.Standort, post.Rufname, post.Telefon, post.Funkgruppen, post.Fuehrungsfahrzeug);
                    var save = Merge(typed, live);

                    // A Rufname only filled in from the Fahrzeug yields to one a peer saved meanwhile,
                    // never to the one the dialog opened with: clearing that is what started the following.
                    if (_rufnameFollowsFahrzeug && live.Rufname is not null
                        && !string.Equals(live.Rufname, _seeded.Rufname, StringComparison.Ordinal))
                    {
                        save = save with { Rufname = live.Rufname };
                    }

                    _session.UpdateLeadershipPost(save.Standort, save.Rufname, save.Telefon, save.Funkgruppen, save.Fuehrungsfahrzeug);
                    _onChanged?.Invoke();
                }

                return true;
        }
    }

    // The live record in the form this dialog seeds and saves its fields, so it lines up with _seeded.
    private Fields Seen(
        string name,
        string? auftrag,
        string? standort,
        string? rufname,
        string? telefon,
        Funkgruppen funkgruppen,
        string? fuehrungsfahrzeug) =>
        new(
            name.Trim(),
            Normalize(auftrag),
            Normalize(standort),
            Normalize(rufname),
            Normalize(telefon),
            InCatalogueSpelling(funkgruppen.Tmo, funkgruppen.Dmo),
            Normalize(StammdatenCatalogue.Normalize(fuehrungsfahrzeug, FahrzeugOptions)));

    // A save writes every field, so one the Lagebuchführer left alone takes the live value: a peer
    // may have changed it meanwhile, and renaming the node must not put back the Auftrag the dialog
    // opened with. A field typed here wins, peer or not. TMO and DMO are one field each.
    private Fields Merge(Fields typed, Fields live) => new(
        Pick(typed.Name, _seeded.Name, live.Name),
        Pick(typed.Auftrag, _seeded.Auftrag, live.Auftrag),
        Pick(typed.Standort, _seeded.Standort, live.Standort),
        Pick(typed.Rufname, _seeded.Rufname, live.Rufname),
        Pick(typed.Telefon, _seeded.Telefon, live.Telefon),
        new Funkgruppen(
            Pick(typed.Funkgruppen.Tmo, _seeded.Funkgruppen.Tmo, live.Funkgruppen.Tmo),
            Pick(typed.Funkgruppen.Dmo, _seeded.Funkgruppen.Dmo, live.Funkgruppen.Dmo)),
        Pick(typed.Fuehrungsfahrzeug, _seeded.Fuehrungsfahrzeug, live.Fuehrungsfahrzeug));

    private static T Pick<T>(T typed, T seeded, T live) =>
        EqualityComparer<T>.Default.Equals(typed, seeded) ? live : typed;

    private static IReadOnlyList<string> Pick(IReadOnlyList<string> typed, IReadOnlyList<string> seeded, IReadOnlyList<string> live) =>
        typed.SequenceEqual(seeded, StringComparer.Ordinal) ? live : typed;

    // An Unterabschnitt needs its Abschnitt still standing; a peer may have dissolved it meanwhile.
    private bool ParentIsGone() =>
        _kind == CommandNodeKind.Unterabschnitt
        && !_session.Incident.CommandNodes.Any(n => n.Id == _parentId && n.IsLive && n.Kind == CommandNodeKind.Abschnitt);

    /// <summary>ABBRECHEN, and Esc: closes at once when nothing was typed, asks first otherwise.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (HasChanges)
        {
            IsDiscardConfirmOpen = true;
            return;
        }

        Closed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ConfirmDiscard()
    {
        IsDiscardConfirmOpen = false;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CancelDiscard() => IsDiscardConfirmOpen = false;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private readonly record struct Fields(
        string Name,
        string? Auftrag,
        string? Standort,
        string? Rufname,
        string? Telefon,
        Funkgruppen Funkgruppen,
        string? Fuehrungsfahrzeug);
}
