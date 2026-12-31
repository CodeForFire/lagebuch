using System.Diagnostics.CodeAnalysis;
using LageBuch.AppLogic.Services;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.CoMeasurement;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Files;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Map;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence;
using LageBuch.Sync;

namespace LageBuch.AppLogic;

/// <summary>
/// The default, fully-offline session: mutations apply straight to the in-memory
/// <see cref="Incident"/>, persist via <see cref="IIncidentStore"/>, and raise <see cref="Changed"/>.
/// Today's solo mode is exactly this with no clients connected. It owns the clock and operator, so
/// the <see cref="IIncidentSession"/> mutation methods drop the arguments the domain methods take.
/// </summary>
public sealed class LocalIncidentSession : IIncidentSession
{
    private readonly IIncidentStore _store;
    private readonly IClock _clock;

    // Set once the damaged original is safe, so that only one copy is made.
    private bool _originalKept;

    private LocalIncidentSession(
        IIncidentStore store, IClock clock, Incident incident, string path, SessionOperator? op, LoadDamage? damage = null)
    {
        _store = store;
        _clock = clock;
        Incident = incident;
        Path = path;
        Operator = op;
        Damage = damage ?? LoadDamage.None;
    }

    public Incident Incident { get; }

    public string Path { get; }

    public SessionOperator? Operator { get; private set; }

    /// <summary>What the file held but could not be read when it was opened (#1106).</summary>
    public LoadDamage Damage { get; }

    /// <summary>Whether <see cref="KeepOriginalAsync"/> has to run before this Einsatz may be edited.</summary>
    public bool MustKeepOriginal => Damage.LosesOriginal && !_originalKept;

    public event Action? Changed;

    // Read-only when there is no operator to attribute edits to, OR the incident is closed
    // (closing keeps its operator for attribution, but a closed incident is irreversibly
    // read-only — the domain rejects mutations either way).
    public bool IsReadOnly => Operator is null || Incident.State == IncidentState.Closed;

    // This device is authoritative — it does its own time-driven logging (see IIncidentSession.IsRemote).
    public bool IsRemote => false;

    // This device owns the incident, so its clock is the host clock.
    public TimeSpan HostClockOffset => TimeSpan.Zero;

    public static LocalIncidentSession StartNew(
        IIncidentStore store,
        IClock clock,
        SessionOperator op,
        string path,
        IEnumerable<ChecklistSeed> checklistSeeds,
        IncidentNumber? incidentNumber = null,
        string? keyword = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(op);

        // The Einsatznummer goes through the factory rather than SetIncidentNumber afterwards, so the
        // automatic "Einsatz begonnen" entry can name it.
        var incident = Incident.Start(clock, op, keyword: keyword, incidentNumber: incidentNumber);
        incident.SeedChecklist(checklistSeeds);
        var session = new LocalIncidentSession(store, clock, incident, path, op);
        session.Save();
        return session;
    }

    public static LocalIncidentSession Open(IIncidentStore store, IClock clock, string path, SessionOperator? op)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (incident, damage) = store.Load(path);
        if (incident.State == IncidentState.Open && op is null)
        {
            throw new InvalidOperationException("Ein offener Einsatz erfordert einen Bearbeiter.");
        }

        if (incident.State == IncidentState.Open && damage.LosesOriginal)
        {
            throw new InvalidOperationException("Eine beschädigte Einsatzdatei wird zuerst schreibgeschützt geöffnet.");
        }

        var effectiveOperator = incident.State == IncidentState.Closed ? null : op;
        return new LocalIncidentSession(store, clock, incident, path, effectiveOperator, damage);
    }

    // Opens any incident read-only, regardless of state, without requiring an operator.
    // The workspace can later upgrade an open incident to editable via ContinueEditing.
    public static LocalIncidentSession OpenReadOnly(IIncidentStore store, IClock clock, string path)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (incident, damage) = store.Load(path);
        return new LocalIncidentSession(store, clock, incident, path, op: null, damage);
    }

    /// <summary>
    /// Copies the damaged Einsatzdatei beside itself and returns the copy's path. The first save
    /// after this overwrites what could not be read, so <see cref="ContinueEditing"/> insists on it.
    /// </summary>
    public async Task<string> KeepOriginalAsync()
    {
        var copy = await _store.KeepDamagedCopyAsync(Path);
        _originalKept = true;
        return copy;
    }

    // Upgrades a read-only-opened, still-open incident to editable by attaching an operator.
    public void ContinueEditing(SessionOperator op)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (Incident.State == IncidentState.Closed)
        {
            throw new InvalidOperationException("Ein abgeschlossener Einsatz kann nicht weiter bearbeitet werden.");
        }

        if (Operator is not null)
        {
            return; // already editable
        }

        if (MustKeepOriginal)
        {
            throw new InvalidOperationException("Von der beschädigten Einsatzdatei gibt es noch keine Kopie.");
        }

        Operator = op;
        Incident.ResumeEditing(_clock, op);
        Save();
        Changed?.Invoke();
    }

    // The host's export. The same path a joined client takes (#465): every attachment's bytes come
    // out of the incident file through GetFileBytesAsync, and PDF attachments get a private temp
    // copy for the merger, which can only read file paths.
    public async Task<byte[]> ExportPdfAsync(IIncidentPdfExporter exporter, IncidentPdfSections sections = IncidentPdfSections.All)
    {
        ArgumentNullException.ThrowIfNull(exporter);
        return (await SessionPdfExport.ExportAsync(this, exporter, _clock, sections)).Pdf;
    }

    // --- IIncidentSession mutation surface: apply → persist → notify. ---
    public Guid AddJournalEntry(EtbDirection direction, string text, string? from = null, string? to = null, Guid? sectionId = null)
    {
        var id = Guid.Empty;
        Mutate(() => id = Incident.AddJournalEntry(_clock, RequireOperator(), direction, text, from, to, sectionId: sectionId).Id);
        return id;
    }

    public void EditJournalEntry(Guid entryId, string text, string? from, string? to) =>
        Mutate(() => Incident.EditJournalEntry(_clock, RequireOperator(), entryId, text, from, to));

    public void AssignJournalEntrySection(Guid entryId, Guid? sectionId) =>
        Mutate(() => Incident.AssignJournalEntrySection(_clock, RequireOperator(), entryId, sectionId));

    public void ToggleChecklistItem(Guid itemId) => Mutate(() => Incident.ToggleChecklistItem(_clock, RequireOperator(), itemId));

    public void AssignRole(
        string role,
        string personName,
        string? callSign = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        string? section = null,
        string? phone = null,
        Guid? nodeId = null,
        RoleSlot slot = RoleSlot.None) =>
        Mutate(() => Incident.AssignRole(_clock, RequireOperator(), role, personName, callSign, from, to, section, phone, nodeId, slot));

    public void TransferRole(Guid assignmentId, string newPersonName, string? newCallSign = null, string? newPhone = null) =>
        Mutate(() => Incident.TransferRole(_clock, RequireOperator(), assignmentId, newPersonName, newCallSign, newPhone));

    public void EditRolePhone(Guid assignmentId, string? phone) =>
        Mutate(() => Incident.EditRolePhone(_clock, RequireOperator(), assignmentId, phone));

    public void EditRoleAssignment(Guid assignmentId, string personName, string? callSign, string? phone, string? section) =>
        Mutate(() => Incident.EditRoleAssignment(_clock, RequireOperator(), assignmentId, personName, callSign, phone, section));

    public void AddCommandNode(
        CommandNodeKind kind,
        string name,
        Guid? parentId = null,
        string? auftrag = null,
        string? standort = null,
        string? funkgruppe = null,
        string? rufname = null,
        string? telefon = null,
        Funkgruppen? funkgruppen = null,
        string? fuehrungsfahrzeug = null) =>
        Mutate(() => Incident.AddCommandNode(
            _clock, RequireOperator(), kind, name, parentId, auftrag, standort, funkgruppe, rufname, telefon, funkgruppen, fuehrungsfahrzeug));

    public void UpdateCommandNode(
        Guid nodeId,
        string name,
        string? auftrag,
        string? standort,
        string? funkgruppe,
        string? rufname,
        string? telefon,
        Funkgruppen? funkgruppen = null,
        string? fuehrungsfahrzeug = null) =>
        Mutate(() => Incident.UpdateCommandNode(
            _clock, RequireOperator(), nodeId, name, auftrag, standort, funkgruppe, rufname, telefon, funkgruppen, fuehrungsfahrzeug));

    public void DissolveCommandNode(Guid nodeId) =>
        Mutate(() => Incident.DissolveCommandNode(_clock, RequireOperator(), nodeId));

    public void MoveCommandNode(Guid nodeId, Guid? parentId, Guid? beforeNodeId) =>
        Mutate(() => Incident.MoveCommandNode(_clock, RequireOperator(), nodeId, parentId, beforeNodeId));

    public void MoveForceUnit(Guid unitId, Guid? nodeId) =>
        Mutate(() => Incident.MoveForceUnit(_clock, RequireOperator(), unitId, nodeId));

    public void SetIncidentLocation(GeoPoint? location) =>
        Mutate(() => Incident.SetLocation(_clock, RequireOperator(), location));

    public void PlaceForceUnit(Guid unitId, GeoPoint? position) =>
        Mutate(() => Incident.PlaceForceUnit(_clock, RequireOperator(), unitId, position));

    public void SetForceUnitVehicleType(Guid unitId, string? vehicleType) =>
        Mutate(() => Incident.SetForceUnitVehicleType(_clock, RequireOperator(), unitId, vehicleType));

    public void MoveForceUnitLabel(Guid unitId, LabelOffset? offset) =>
        Mutate(() => Incident.MoveForceUnitLabel(_clock, RequireOperator(), unitId, offset));

    public void PlaceCommandNode(Guid nodeId, GeoPoint? position) =>
        Mutate(() => Incident.PlaceCommandNode(_clock, RequireOperator(), nodeId, position));

    public void MoveCommandNodeLabel(Guid nodeId, LabelOffset? offset) =>
        Mutate(() => Incident.MoveCommandNodeLabel(_clock, RequireOperator(), nodeId, offset));

    public void AddMapSign(string key, string name, GeoPoint position) =>
        Mutate(() => Incident.AddMapSign(_clock, RequireOperator(), key, name, position));

    public void MoveMapSign(Guid signId, GeoPoint position) =>
        Mutate(() => Incident.MoveMapSign(_clock, RequireOperator(), signId, position));

    public void ChangeMapSign(Guid signId, bool? isSuspected = null, bool? isAcute = null, int? turnBy = null) =>
        Mutate(() => Incident.ChangeMapSign(_clock, RequireOperator(), signId, isSuspected, isAcute, turnBy));

    public void RemoveMapSign(Guid signId) =>
        Mutate(() => Incident.RemoveMapSign(_clock, RequireOperator(), signId));

    public void AddMapSketch(string key, string name, bool isArea, IReadOnlyList<GeoPoint> points) =>
        Mutate(() => Incident.AddMapSketch(_clock, RequireOperator(), key, name, isArea, points));

    public void ChangeMapSketch(
        Guid sketchId, string? label = null, IReadOnlyList<GeoPoint>? points = null, bool? isPlanned = null, bool? isReversed = null, bool? hasArrows = null) =>
        Mutate(() => Incident.ChangeMapSketch(_clock, RequireOperator(), sketchId, label, points, isPlanned, isReversed, hasArrows));

    public void RemoveMapSketch(Guid sketchId) =>
        Mutate(() => Incident.RemoveMapSketch(_clock, RequireOperator(), sketchId));

    public void PlaceRoleAssignment(Guid assignmentId, Guid? nodeId, RoleSlot slot) =>
        Mutate(() => Incident.PlaceRoleAssignment(_clock, RequireOperator(), assignmentId, nodeId, slot));

    public void EndRoleAssignment(Guid assignmentId) =>
        Mutate(() => Incident.EndRoleAssignment(_clock, RequireOperator(), assignmentId));

    public void AdoptFreeTextSection(string section) =>
        Mutate(() => Incident.AdoptFreeTextSection(_clock, RequireOperator(), section));

    public void SetNavVisibility(string key, bool visible) =>
        Mutate(() => Incident.SetNavVisibility(key, visible));

    public void AddChecklist(ChecklistSeed seed) =>
        Mutate(() => Incident.AddChecklist(_clock, RequireOperator(), seed));

    public void UpdateLeadershipPost(
        string? standort, string? rufname, string? telefon, Funkgruppen? funkgruppen, string? fuehrungsfahrzeug = null) =>
        Mutate(() => Incident.UpdateLeadershipPost(_clock, RequireOperator(), standort, rufname, telefon, funkgruppen, fuehrungsfahrzeug));

    public void SetDispatchChannel(string? channel) =>
        Mutate(() => Incident.SetDispatchChannel(_clock, RequireOperator(), channel));

    public void SetLagefuehrung(Guid? nodeId) =>
        Mutate(() => Incident.SetLagefuehrung(_clock, RequireOperator(), nodeId));

    public void AddForceUnit(
        string brigade,
        int personnelCount,
        string? callSign = null,
        string? status = null,
        string? notes = null,
        int scbaCount = 0,
        int officerCount = 0,
        int zugfuehrerCount = 0,
        string? vehicleType = null) =>
        Mutate(() => Incident.AddForceUnit(_clock, RequireOperator(), brigade, personnelCount, callSign, status, notes, scbaCount, officerCount, zugfuehrerCount, vehicleType));

    public void UpdateForceUnit(Guid unitId, string? status, string? notes) =>
        Mutate(() => Incident.UpdateForceUnit(_clock, RequireOperator(), unitId, status, notes));

    public void UpdateForceStrength(Guid unitId, int officerCount, int personnelCount, int scbaCount, int zugfuehrerCount = 0) =>
        Mutate(() => Incident.UpdateForceStrength(_clock, RequireOperator(), unitId, officerCount, personnelCount, scbaCount, zugfuehrerCount));

    public void RemoveForceUnit(Guid unitId) =>
        Mutate(() => Incident.RemoveForceUnit(_clock, RequireOperator(), unitId));

    public void AddTask(string text, string? assignee, TaskImportance importance, TaskUrgency urgency, int timerMinutes, Guid? sourceEntryId = null) =>
        Mutate(() => Incident.AddTask(_clock, RequireOperator(), text, assignee, importance, urgency, timerMinutes, sourceEntryId));

    public void SetTaskCompleted(Guid taskId, bool isDone) =>
        Mutate(() => Incident.SetTaskCompleted(taskId, isDone, _clock, RequireOperator()));

    public void AddInvolvedParty(string name, string? phone, string? notes) =>
        Mutate(() => Incident.AddInvolvedParty(_clock, RequireOperator(), name, phone, notes));

    public void UpdateInvolvedParty(Guid partyId, string name, string? phone, string? notes) =>
        Mutate(() => Incident.UpdateInvolvedParty(partyId, name, phone, notes));

    public void RemoveInvolvedParty(Guid partyId) =>
        Mutate(() => Incident.RemoveInvolvedParty(partyId));

    public void SetInvolvedPartyDwelling(Guid partyId, Guid? dwellingId) =>
        Mutate(() => Incident.SetInvolvedPartyDwelling(partyId, dwellingId));

    public void SetInvolvedPartyWhereabouts(Guid partyId, string? whereabouts) =>
        Mutate(() => Incident.SetInvolvedPartyWhereabouts(_clock, partyId, whereabouts));

    public void AddSituationReport(
        string? reporter, string? location, string? situation, string? measures, string? units, string? requests) =>
        Mutate(() => Incident.AddSituationReport(_clock, RequireOperator(), reporter, location, situation, measures, units, requests));

    public void UpdateSituationReport(
        Guid reportId, string? reporter, string? location, string? situation, string? measures, string? units, string? requests) =>
        Mutate(() => Incident.UpdateSituationReport(reportId, reporter, location, situation, measures, units, requests));

    public void RemoveSituationReport(Guid reportId) =>
        Mutate(() => Incident.RemoveSituationReport(reportId));

    public void SendSituationReport(Guid reportId, string dispatchCentreName) =>
        Mutate(() => Incident.SendSituationReport(_clock, RequireOperator(), reportId, dispatchCentreName));

    public void IssueItem(string device, string issuedTo, string? issuedToPhone, string? issuedToDetails, string? remark) =>
        Mutate(() => Incident.IssueItem(_clock, RequireOperator(), device, issuedTo, issuedToPhone, issuedToDetails, remark));

    public void UpdateIssuedItem(Guid itemId, string device, string issuedTo, string? issuedToPhone, string? issuedToDetails, string? remark) =>
        Mutate(() => Incident.UpdateIssuedItem(itemId, device, issuedTo, issuedToPhone, issuedToDetails, remark));

    public void ReturnIssuedItem(Guid itemId) =>
        Mutate(() => Incident.ReturnIssuedItem(_clock, RequireOperator(), itemId));

    public void UndoIssuedItemReturn(Guid itemId) =>
        Mutate(() => Incident.UndoIssuedItemReturn(itemId));

    public void RemoveIssuedItem(Guid itemId) =>
        Mutate(() => Incident.RemoveIssuedItem(itemId));

    public void UpdateTask(Guid taskId, string text, string? assignee, TaskImportance importance, TaskUrgency urgency) =>
        Mutate(() => Incident.UpdateTask(taskId, text, assignee, importance, urgency));

    public void ExtendTaskTimer(Guid taskId, int minutes) =>
        Mutate(() => Incident.ExtendTaskTimer(taskId, minutes, _clock));

    public void SetTaskTimer(Guid taskId, int minutes) =>
        Mutate(() => Incident.SetTaskTimer(taskId, minutes, _clock));

    // Synchronous underneath: a duplicate throws before the caller's await, exactly as it did when
    // this returned void, and nothing here waits on I/O the token could cancel.
    public Task AddScbaTruppAsync(
        string designation,
        IEnumerable<TruppMember> members,
        int entryPressure,
        int? truppNumber = null,
        string? callSign = null,
        string? task = null,
        int maxDurationMinutes = AtemschutzTrupp.DefaultMaxDurationMinutes,
        int returnPressureBar = AtemschutzTrupp.DefaultReturnPressureBar,
        int pressureControlIntervalMinutes = AtemschutzTrupp.DefaultPressureControlIntervalMinutes,
        CancellationToken cancellationToken = default)
    {
        Mutate(() => Incident.AddScbaTrupp(
            _clock,
            designation,
            members,
            entryPressure,
            truppNumber,
            callSign,
            task,
            maxDurationMinutes,
            returnPressureBar,
            pressureControlIntervalMinutes));
        return Task.CompletedTask;
    }

    public void StartScbaTrupp(Guid truppId) =>
        Mutate(() => Incident.StartScbaTrupp(_clock, truppId));

    public void RecordScbaPressure(Guid truppId, int bar, string? location = null) =>
        Mutate(() => Incident.RecordScbaPressure(_clock, truppId, bar, location));

    public void WithdrawScbaTrupp(Guid truppId) =>
        Mutate(() => Incident.WithdrawScbaTrupp(_clock, truppId));

    public void MarkScbaRemoved(Guid truppId) =>
        Mutate(() => Incident.MarkScbaRemoved(_clock, truppId));

    public void SetScbaSafetyTrupp(Guid truppId, Guid? safetyTruppId) =>
        Mutate(() => Incident.SetScbaSafetyTrupp(truppId, safetyTruppId));

    // Synchronous underneath, as AddScbaTruppAsync is: a domain guard throws before the caller's await.
    public Task<bool> ChangeScbaTruppTypeAsync(
        Guid truppId,
        string designation,
        int maxDurationMinutes,
        int pressureControlIntervalMinutes,
        CancellationToken cancellationToken = default)
    {
        Mutate(() => Incident.ChangeScbaTruppType(truppId, designation, maxDurationMinutes, pressureControlIntervalMinutes));
        return Task.FromResult(true);
    }

    public void SetIncidentNumber(IncidentNumber? number) => Mutate(() => Incident.SetIncidentNumber(number));

    public void SetKeyword(string? keyword) => Mutate(() => Incident.SetKeyword(keyword));

    public void SetAddress(string? street, string? district, string? houseNumber = null, string? postalCode = null, string? place = null) =>
        Mutate(() => Incident.SetAddress(street, district, houseNumber, postalCode, place));

    public void SetStatus(string? status) => Mutate(() => Incident.SetStatus(status));

    public void UpsertTimer(string key, DateTimeOffset cycleAnchor, int intervalMinutes, int recurringIntervalMinutes, bool isRunning) =>
        Mutate(() => Incident.UpsertTimer(key, cycleAnchor, intervalMinutes, recurringIntervalMinutes, isRunning));

    public async Task AddFileAsync(string fileName, string contentType, byte[] bytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var file = Incident.AddFile(_clock, RequireOperator(), fileName, contentType, bytes.LongLength);
        Save();

        // The bytes live in the incident file, so the file and the incident_files row must exist
        // before the write. A brand-new incident is still in the writer queue until this returns.
        // Changed is raised either way: the domain and the saved metadata already hold the file,
        // so a failed byte write must still refresh the views before it reaches the caller.
        try
        {
            await _store.FlushAsync(cancellationToken);
            await _store.SaveFileBytesAsync(Path, IncidentFile.StorageFileName(file.Id, file.FileName), bytes, cancellationToken);
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Streams attachment bytes for a file already recorded on <see cref="Incident"/> elsewhere — used
    /// by the host after applying a joined client's <c>AddFileCommand</c> via
    /// <see cref="LageBuch.Sync.CommandApplier"/>, where the metadata mutation and the byte transfer
    /// are two separate requests (issue #167 P1 #2: the client PUTs the raw bytes directly rather than
    /// riding them on the command), so this is called from the upload handler, not
    /// <see cref="AddFileAsync"/>.
    /// </summary>
    public async Task SaveFileStreamAsync(string storageFileName, Stream source, CancellationToken cancellationToken = default)
    {
        // The incident file must exist before bytes can go into it; see AddFileAsync.
        await _store.FlushAsync(cancellationToken);
        await _store.SaveFileStreamAsync(Path, storageFileName, source, cancellationToken);
    }

    public async Task<byte[]?> GetFileBytesAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = Incident.Files.FirstOrDefault(f => f.Id == fileId);
        return file is null ? null : await _store.TryReadFileBytesAsync(Path, IncidentFile.StorageFileName(file.Id, file.FileName), cancellationToken);
    }

    public void RenameFile(Guid fileId, string? displayName) => Mutate(() => Incident.RenameFile(fileId, displayName));

    public async Task RemoveFileAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        var file = Incident.RemoveFile(_clock, RequireOperator(), fileId);

        // The metadata removal is persisted first, so a failing byte delete cannot leave the file
        // with a row that memory no longer has. Save only queues the write, so it is flushed before
        // the delete. The failure still reaches the caller; Changed is raised either way because
        // the domain already changed.
        Save();
        try
        {
            await _store.FlushAsync(cancellationToken);
            await _store.DeleteFileBytesAsync(Path, IncidentFile.StorageFileName(file.Id, file.FileName), cancellationToken);
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    public async Task<Guid> AddMapOverlayAsync(
        string fileName, string contentType, byte[] bytes, MapOverlaySummary summary, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var op = RequireOperator();
        var overlay = Incident.AddMapOverlay(
            _clock, op, Guid.NewGuid(), Guid.NewGuid(), fileName, contentType, bytes.LongLength, summary);
        var file = Incident.Files.First(f => f.Id == overlay.FileId);
        Save();

        // As AddFileAsync: the incident file must exist before the bytes go in, so the Ebene is
        // recorded first. Should the bytes not go in, the Ebene is taken back out -- an Ebene without
        // its file is drawn from nothing -- even if the Einsatz was closed while they were being
        // written, and the storage failure is what reaches the caller. Changed is raised either way,
        // because the domain changed.
        try
        {
            await _store.FlushAsync(cancellationToken);
            await _store.SaveFileBytesAsync(Path, IncidentFile.StorageFileName(file.Id, file.FileName), bytes, cancellationToken);
            return overlay.Id;
        }
        catch
        {
            Incident.DiscardFailedMapOverlay(_clock, op, overlay.Id);
            Save();
            throw;
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    public async Task RemoveMapOverlayAsync(Guid overlayId, CancellationToken cancellationToken = default)
    {
        var file = Incident.RemoveMapOverlay(_clock, RequireOperator(), overlayId);

        // As RemoveFileAsync: the metadata removal is persisted before the bytes are wiped.
        Save();
        try
        {
            if (file is not null)
            {
                await _store.FlushAsync(cancellationToken);
                await _store.DeleteFileBytesAsync(Path, IncidentFile.StorageFileName(file.Id, file.FileName), cancellationToken);
            }
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Deletes an attachment's bytes only, without touching the domain — used by the host (see
    /// <c>LageBuch.Sync.Hosting.IncidentHost</c>) after applying a joined client's
    /// <c>RemoveFileCommand</c> via <see cref="LageBuch.Sync.CommandApplier"/>, whose metadata
    /// mutation already ran on the UI thread; this byte delete runs off it and throws if the bytes cannot be wiped, mirroring
    /// <see cref="SaveFileStreamAsync"/>'s split for <c>AddFileCommand</c>'s upload half.
    /// A failure also raises <see cref="FileBytesNotWiped"/> before it propagates (#762).
    /// </summary>
    public async Task DeleteFileBytesAsync(string storageFileName, CancellationToken cancellationToken = default)
    {
        try
        {
            await _store.DeleteFileBytesAsync(Path, storageFileName, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            FileBytesNotWiped?.Invoke(ex);
            throw;
        }
    }

    /// <summary>
    /// Raised when <see cref="DeleteFileBytesAsync"/> fails, on whatever thread the host's request
    /// runs on. The joined client only gets a 500; this is how the host's own Lagebuchführer, who
    /// hands this file on, learns that a removed attachment's bytes are still in it (#762).
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1003",
        Justification = "A plain Exception payload doesn't warrant a bespoke EventArgs type; matches IIncidentStore.SaveFailed.")]
    public event Action<Exception>? FileBytesNotWiped;

    public void AddCoBuilding(
        string name,
        int floorCount,
        int apartmentsPerFloor,
        int undergroundFloorCount = 0,
        IReadOnlyDictionary<string, string?>? apartmentLabels = null,
        IReadOnlyList<GasDefinition>? gases = null) =>
        Mutate(() => Incident.AddCoBuilding(_clock, RequireOperator(), name, floorCount, apartmentsPerFloor, undergroundFloorCount, apartmentLabels, gases));

    public void UpdateCoBuildingStructure(Guid buildingId, int floorCount, int apartmentsPerFloor, int undergroundFloorCount = 0) =>
        Mutate(() => Incident.UpdateCoBuildingStructure(_clock, RequireOperator(), buildingId, floorCount, apartmentsPerFloor, undergroundFloorCount));

    public void RemoveCoBuilding(Guid buildingId) =>
        Mutate(() => Incident.RemoveCoBuilding(_clock, RequireOperator(), buildingId));

    public void RecordCoValues(Guid buildingId, int floorOrdinal, int apartmentNumber, IReadOnlyDictionary<Guid, decimal?> values) =>
        Mutate(() => Incident.RecordCoValues(_clock, RequireOperator(), buildingId, floorOrdinal, apartmentNumber, values));

    public void SetDwellingStatus(Guid buildingId, int floorOrdinal, int apartmentNumber, DwellingStatus status) =>
        Mutate(() => Incident.SetDwellingStatus(_clock, RequireOperator(), buildingId, floorOrdinal, apartmentNumber, status));

    public void SetDwellingDetails(Guid buildingId, int floorOrdinal, int apartmentNumber, string? residentName, KeyAvailability keyAvailable, string? keyNumber = null) =>
        Mutate(() => Incident.SetDwellingDetails(buildingId, floorOrdinal, apartmentNumber, residentName, keyAvailable, keyNumber));

    public void SetFloorDescription(Guid buildingId, int floorOrdinal, string? description) =>
        Mutate(() => Incident.SetFloorDescription(buildingId, floorOrdinal, description));

    public void SetApartmentLabel(Guid buildingId, int floorOrdinal, int apartmentNumber, string? label) =>
        Mutate(() => Incident.SetApartmentLabel(buildingId, floorOrdinal, apartmentNumber, label));

    public void SetApartmentCount(Guid buildingId, int floorOrdinal, int count) =>
        Mutate(() => Incident.SetApartmentCount(_clock, RequireOperator(), buildingId, floorOrdinal, count));

    public void RemoveDwellings(Guid buildingId, int floorOrdinal, IReadOnlyList<int> apartmentNumbers) =>
        Mutate(() => Incident.RemoveDwellings(_clock, RequireOperator(), buildingId, floorOrdinal, apartmentNumbers));

    public void Close()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException("Der Einsatz ist bereits abgeschlossen.");
        }

        Incident.Close(_clock, RequireOperator());
        Save();
        Changed?.Invoke();
    }

    public void ChangeOperator(SessionOperator op)
    {
        ArgumentNullException.ThrowIfNull(op);
        var from = RequireOperator();
        if (from == op)
        {
            return;
        }

        Mutate(() =>
        {
            Incident.ChangeOperator(_clock, from, op);
            Operator = op;
        });
    }

    private void Mutate(Action apply)
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException("Der Einsatz ist bereits abgeschlossen.");
        }

        apply();
        Save();
        Changed?.Invoke();
    }

    public void Save() => _store.Save(Path, Incident);

    /// <summary>
    /// Persists and announces a change applied to <see cref="Incident"/> from outside this session's
    /// own mutation methods — specifically a command the host received from a joined client (applied
    /// via <c>CommandApplier</c>). Raising <see cref="Changed"/> refreshes the host's own UI and,
    /// through the host's <see cref="Changed"/> subscription, rebroadcasts the new snapshot to every
    /// client — so a client's edit travels the exact same path as one the host typed itself (§5).
    /// </summary>
    public void SaveExternalChange()
    {
        Save();
        Changed?.Invoke();
    }

    private SessionOperator RequireOperator() =>
        Operator ?? throw new InvalidOperationException("Kein Bearbeiter für diese Änderung vorhanden.");
}
