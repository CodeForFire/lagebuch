using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.CoMeasurement;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Files;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Map;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;

namespace LageBuch.Sync;

/// <summary>
/// Applies a received <see cref="SyncCommand"/> to the host's authoritative <see cref="Incident"/>.
/// The inverse of the ViewModel → command mapping: each command invokes the matching domain
/// mutation, stamped with the <b>host's</b> clock (authoritative) and the <b>command's</b> operator
/// (per-device attribution, §6) where the domain method takes one. The same domain guards that
/// protect a local edit protect a remote one — e.g. a command against a closed incident throws
/// <see cref="IncidentClosedException"/>, exactly as a local mutation would.
/// </summary>
public static class CommandApplier
{
    /// <param name="command">The received command to apply.</param>
    /// <param name="incident">The host's authoritative aggregate to mutate.</param>
    /// <param name="clock">The host's clock — authoritative timestamps for every applied command.</param>
    /// <returns>
    /// The newly recorded <see cref="IncidentFile"/> for an <see cref="AddFileCommand"/>, or the
    /// just-removed one for a <see cref="RemoveFileCommand"/> or <see cref="RemoveMapOverlayCommand"/>
    /// (and the new one for an <see cref="AddMapOverlayCommand"/>) — all informational, since the
    /// attachment's bytes never travel through either command (issue #167 P1 #2: they ride
    /// <see cref="SyncProtocol.FilesPath"/> as a separate request, keyed by the id the command
    /// already carries). Callers use the returned <see cref="IncidentFile.FileName"/> to add or
    /// delete the bytes on disk. Null for every other command.
    /// </returns>
    public static IncidentFile? Apply(SyncCommand command, Incident incident, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(clock);

        switch (command)
        {
            case AddJournalEntryCommand c:
                RequirePartiesWithinCap(c.Direction, c.From, c.To);
                incident.AddJournalEntry(clock, Operator(c.Operator), c.Direction, c.Text, c.From, c.To, c.EntryId, c.SectionId);
                break;
            case EditJournalEntryCommand c:
                incident.EditJournalEntry(clock, Operator(c.Operator), c.EntryId, c.Text, c.From, c.To);
                break;
            case AssignJournalEntrySectionCommand c:
                incident.AssignJournalEntrySection(clock, Operator(c.Operator), c.EntryId, c.SectionId);
                break;
            case ChangeOperatorCommand c:
                incident.ChangeOperator(clock, Operator(c.From), Operator(c.To));
                break;
            case ToggleChecklistItemCommand c:
                incident.ToggleChecklistItem(clock, Operator(c.Operator), c.ItemId);
                break;
            case AssignRoleCommand c:
                incident.AssignRole(clock, Operator(c.Operator), c.Role, c.PersonName, c.CallSign, c.From, c.To, c.Section, c.Phone, c.NodeId, c.Slot);
                break;
            case TransferRoleCommand c:
                incident.TransferRole(clock, Operator(c.Operator), c.AssignmentId, c.NewPersonName, c.NewCallSign, c.NewPhone);
                break;
            case EditRolePhoneCommand c:
                incident.EditRolePhone(clock, Operator(c.Operator), c.AssignmentId, c.Phone);
                break;
            case EditRoleAssignmentCommand c:
                incident.EditRoleAssignment(clock, Operator(c.Operator), c.AssignmentId, c.PersonName, c.CallSign, c.Phone, c.Section);
                break;
            case AddCommandNodeCommand c:
                incident.AddCommandNode(
                    clock,
                    Operator(c.Operator),
                    c.Kind,
                    c.Name,
                    c.ParentId,
                    c.Auftrag,
                    c.Standort,
                    c.Funkgruppe,
                    c.Rufname,
                    c.Telefon,
                    new Funkgruppen(c.FunkgruppenTmo, c.FunkgruppenDmo),
                    c.Fuehrungsfahrzeug);
                break;
            case UpdateCommandNodeCommand c:
                incident.UpdateCommandNode(
                    clock,
                    Operator(c.Operator),
                    c.NodeId,
                    c.Name,
                    c.Auftrag,
                    c.Standort,
                    c.Funkgruppe,
                    c.Rufname,
                    c.Telefon,
                    new Funkgruppen(c.FunkgruppenTmo, c.FunkgruppenDmo),
                    c.Fuehrungsfahrzeug);
                break;
            case DissolveCommandNodeCommand c:
                incident.DissolveCommandNode(clock, Operator(c.Operator), c.NodeId);
                break;
            case PlaceRoleAssignmentCommand c:
                incident.PlaceRoleAssignment(clock, Operator(c.Operator), c.AssignmentId, c.NodeId, c.Slot);
                break;
            case EndRoleAssignmentCommand c:
                incident.EndRoleAssignment(clock, Operator(c.Operator), c.AssignmentId);
                break;
            case AdoptFreeTextSectionCommand c:
                incident.AdoptFreeTextSection(clock, Operator(c.Operator), c.Section);
                break;
            case MoveCommandNodeCommand c:
                incident.MoveCommandNode(clock, Operator(c.Operator), c.NodeId, c.ParentId, c.BeforeNodeId);
                break;
            case MoveForceUnitCommand c:
                incident.MoveForceUnit(clock, Operator(c.Operator), c.UnitId, c.NodeId);
                break;
            case SetIncidentLocationCommand c:
                incident.SetLocation(clock, Operator(c.Operator), Position(c.Latitude, c.Longitude));
                break;
            case PlaceForceUnitCommand c:
                incident.PlaceForceUnit(clock, Operator(c.Operator), c.UnitId, Position(c.Latitude, c.Longitude));
                break;
            case SetForceUnitVehicleTypeCommand c:
                incident.SetForceUnitVehicleType(clock, Operator(c.Operator), c.UnitId, c.VehicleType);
                break;
            case MoveForceUnitLabelCommand c:
                incident.MoveForceUnitLabel(clock, Operator(c.Operator), c.UnitId, Offset(c.Dx, c.Dy));
                break;
            case PlaceCommandNodeCommand c:
                incident.PlaceCommandNode(clock, Operator(c.Operator), c.NodeId, Position(c.Latitude, c.Longitude));
                break;
            case MoveCommandNodeLabelCommand c:
                incident.MoveCommandNodeLabel(clock, Operator(c.Operator), c.NodeId, Offset(c.Dx, c.Dy));
                break;
            case AddMapSignCommand c:
                incident.AddMapSign(clock, Operator(c.Operator), c.Key, c.Name, RequiredPosition(c.Latitude, c.Longitude));
                break;
            case MoveMapSignCommand c:
                incident.MoveMapSign(clock, Operator(c.Operator), c.SignId, RequiredPosition(c.Latitude, c.Longitude));
                break;
            case ChangeMapSignCommand c:
                incident.ChangeMapSign(clock, Operator(c.Operator), c.SignId, c.IsSuspected, c.IsAcute, c.TurnBy);
                break;
            case RemoveMapSignCommand c:
                incident.RemoveMapSign(clock, Operator(c.Operator), c.SignId);
                break;
            case AddMapSketchCommand c:
                incident.AddMapSketch(clock, Operator(c.Operator), c.Key, c.Name, c.IsArea, Positions(c.Points ?? []));
                break;
            case ChangeMapSketchCommand c:
                incident.ChangeMapSketch(
                    clock, Operator(c.Operator), c.SketchId, c.Label, c.Points is null ? null : Positions(c.Points), c.IsPlanned, c.IsReversed, c.HasArrows);
                break;
            case RemoveMapSketchCommand c:
                incident.RemoveMapSketch(clock, Operator(c.Operator), c.SketchId);
                break;
            case SetNavVisibilityCommand c:
                incident.SetNavVisibility(c.Key, c.Visible);
                break;
            case AddChecklistCommand c:
                incident.AddChecklist(
                    clock,
                    Operator(c.Operator),
                    new ChecklistSeed(c.TemplateId, c.Title, ToSeedItems(c.Items)));
                break;
            case UpdateLeadershipPostCommand c:
                incident.UpdateLeadershipPost(
                    clock,
                    Operator(c.Operator),
                    c.Standort,
                    c.Rufname,
                    c.Telefon,
                    new Funkgruppen(c.FunkgruppenTmo, c.FunkgruppenDmo),
                    c.Fuehrungsfahrzeug);
                break;
            case SetDispatchChannelCommand c:
                incident.SetDispatchChannel(clock, Operator(c.Operator), c.Channel);
                break;
            case SetLagefuehrungCommand c:
                incident.SetLagefuehrung(clock, Operator(c.Operator), c.NodeId);
                break;
            case AddForceUnitCommand c:
                incident.AddForceUnit(
                    clock,
                    Operator(c.Operator),
                    c.Brigade,
                    c.PersonnelCount,
                    c.CallSign,
                    c.Status,
                    c.Notes,
                    c.ScbaCount,
                    c.OfficerCount,
                    c.ZugfuehrerCount,
                    c.VehicleType);
                break;
            case UpdateForceUnitCommand c:
                incident.UpdateForceUnit(clock, Operator(c.Operator), c.UnitId, c.Status, c.Notes);
                break;
            case UpdateForceStrengthCommand c:
                incident.UpdateForceStrength(
                    clock,
                    Operator(c.Operator),
                    c.UnitId,
                    c.OfficerCount,
                    c.PersonnelCount,
                    c.ScbaCount,
                    c.ZugfuehrerCount);
                break;
            case RemoveForceUnitCommand c:
                incident.RemoveForceUnit(clock, Operator(c.Operator), c.UnitId);
                break;
            case AddScbaTruppCommand c:
                incident.AddScbaTrupp(
                    clock,
                    c.Designation,
                    c.Members.Select(m => new TruppMember(m.Role, m.Name)),
                    c.EntryPressure,
                    c.TruppNumber,
                    c.CallSign,
                    c.Task,
                    c.MaxDurationMinutes,
                    c.ReturnPressureBar,
                    c.PressureControlIntervalMinutes);
                break;
            case StartScbaTruppCommand c:
                incident.StartScbaTrupp(clock, c.TruppId);
                break;
            case RecordScbaPressureCommand c:
                incident.RecordScbaPressure(clock, c.TruppId, c.Bar, c.Location);
                break;
            case WithdrawScbaTruppCommand c:
                incident.WithdrawScbaTrupp(clock, c.TruppId);
                break;
            case MarkScbaRemovedCommand c:
                incident.MarkScbaRemoved(clock, c.TruppId);
                break;
            case SetScbaSafetyTruppCommand c:
                incident.SetScbaSafetyTrupp(c.TruppId, c.SafetyTruppId);
                break;
            case ChangeScbaTruppTypeCommand c:
                incident.ChangeScbaTruppType(c.TruppId, c.Designation, c.MaxDurationMinutes, c.PressureControlIntervalMinutes);
                break;
            case SetIncidentNumberCommand c:
                incident.SetIncidentNumber(c.IncidentNumber is { } n ? new IncidentNumber(n) : null);
                break;
            case SetKeywordCommand c:
                incident.SetKeyword(c.Keyword);
                break;
            case SetAddressCommand c:
                incident.SetAddress(c.Street, c.District, c.HouseNumber, c.PostalCode, c.Place);
                break;
            case SetStatusCommand c:
                incident.SetStatus(c.Status);
                break;
            case CloseIncidentCommand c:
                incident.Close(clock, Operator(c.Operator));
                break;
            case AddFileCommand c:
                return incident.AddFile(clock, Operator(c.Operator), c.FileId, c.FileName, c.ContentType, c.SizeBytes);
            case RenameFileCommand c:
                incident.RenameFile(c.FileId, c.DisplayName);
                break;
            case RemoveFileCommand c:
                return incident.RemoveFile(clock, Operator(c.Operator), c.FileId);
            case AddMapOverlayCommand c:
                incident.AddMapOverlay(
                    clock,
                    Operator(c.Operator),
                    c.OverlayId,
                    c.FileId,
                    c.FileName,
                    c.ContentType,
                    c.SizeBytes,
                    new MapOverlaySummary(
                        c.Name,
                        c.FrameCount,
                        c.FirstTime,
                        c.LastTime,
                        c.Kind,
                        GeoBox.TryCreate(c.West, c.South, c.East, c.North),
                        c.Attribution,
                        c.HoseLine?.ToDomain()));
                return incident.Files.First(f => f.Id == c.FileId);
            case RemoveMapOverlayCommand c:
                return incident.RemoveMapOverlay(clock, Operator(c.Operator), c.OverlayId);
            case AddTaskCommand c:
                incident.AddTask(
                    clock,
                    Operator(c.Operator),
                    c.Text,
                    c.Assignee,
                    c.Importance,
                    c.Urgency,
                    c.TimerMinutes,
                    c.SourceEntryId);
                break;
            case SetTaskCompletedCommand c:
                incident.SetTaskCompleted(c.TaskId, c.IsDone, clock, Operator(c.Operator));
                break;
            case AddInvolvedPartyCommand c:
                incident.AddInvolvedParty(clock, Operator(c.Operator), c.Name, c.Phone, c.Notes);
                break;
            case UpdateInvolvedPartyCommand c:
                incident.UpdateInvolvedParty(c.PartyId, c.Name, c.Phone, c.Notes);
                break;
            case RemoveInvolvedPartyCommand c:
                incident.RemoveInvolvedParty(c.PartyId);
                break;
            case SetInvolvedPartyDwellingCommand c:
                incident.SetInvolvedPartyDwelling(c.PartyId, c.DwellingId);
                break;
            case SetInvolvedPartyWhereaboutsCommand c:
                incident.SetInvolvedPartyWhereabouts(clock, c.PartyId, c.Whereabouts);
                break;
            case AddSituationReportCommand c:
                incident.AddSituationReport(
                    clock, Operator(c.Operator), c.Reporter, c.Location, c.Situation, c.Measures, c.Units, c.Requests);
                break;
            case UpdateSituationReportCommand c:
                incident.UpdateSituationReport(c.ReportId, c.Reporter, c.Location, c.Situation, c.Measures, c.Units, c.Requests);
                break;
            case RemoveSituationReportCommand c:
                incident.RemoveSituationReport(c.ReportId);
                break;
            case SendSituationReportCommand c:
                incident.SendSituationReport(clock, Operator(c.Operator), c.ReportId, c.DispatchCentreName);
                break;
            case IssueItemCommand c:
                incident.IssueItem(clock, Operator(c.Operator), c.Device, c.IssuedTo, c.IssuedToPhone, c.IssuedToDetails, c.Remark);
                break;
            case UpdateIssuedItemCommand c:
                incident.UpdateIssuedItem(c.ItemId, c.Device, c.IssuedTo, c.IssuedToPhone, c.IssuedToDetails, c.Remark);
                break;
            case ReturnIssuedItemCommand c:
                incident.ReturnIssuedItem(clock, Operator(c.Operator), c.ItemId);
                break;
            case UndoIssuedItemReturnCommand c:
                incident.UndoIssuedItemReturn(c.ItemId);
                break;
            case RemoveIssuedItemCommand c:
                incident.RemoveIssuedItem(c.ItemId);
                break;
            case UpdateTaskCommand c:
                incident.UpdateTask(c.TaskId, c.Text, c.Assignee, c.Importance, c.Urgency);
                break;
            case ExtendTaskTimerCommand c:
                incident.ExtendTaskTimer(c.TaskId, c.Minutes, clock);
                break;
            case SetTaskTimerCommand c:
                incident.SetTaskTimer(c.TaskId, c.Minutes, clock);
                break;
            case AddCoBuildingCommand c:
                incident.AddCoBuilding(clock, Operator(c.Operator), c.Name, c.FloorCount, c.ApartmentsPerFloor, c.UndergroundFloorCount, c.ApartmentLabels, c.Gases?.OfType<GasDefinitionDto>().Select(g => g.ToDefinition()));
                break;
            case UpdateCoBuildingStructureCommand c:
                incident.UpdateCoBuildingStructure(clock, Operator(c.Operator), c.BuildingId, c.FloorCount, c.ApartmentsPerFloor, c.UndergroundFloorCount);
                break;
            case RemoveCoBuildingCommand c:
                incident.RemoveCoBuilding(clock, Operator(c.Operator), c.BuildingId);
                break;
            case RecordCoValuesCommand c:
                incident.RecordCoValues(clock, Operator(c.Operator), c.BuildingId, c.FloorOrdinal, c.ApartmentNumber, GasValues(c.Values));
                break;
            case SetDwellingStatusCommand c:
                incident.SetDwellingStatus(clock, Operator(c.Operator), c.BuildingId, c.FloorOrdinal, c.ApartmentNumber, c.Status);
                break;
            case UpdateDwellingDetailsCommand c:
                incident.SetDwellingDetails(c.BuildingId, c.FloorOrdinal, c.ApartmentNumber, c.ResidentName, KeyAvailabilityEncoding.FromNullableBool(c.KeyAvailable), c.KeyNumber);
                break;
            case SetFloorDescriptionCommand c:
                incident.SetFloorDescription(c.BuildingId, c.FloorOrdinal, c.Description);
                break;
            case SetApartmentLabelCommand c:
                incident.SetApartmentLabel(c.BuildingId, c.FloorOrdinal, c.ApartmentNumber, c.Label);
                break;
            case SetApartmentCountCommand c:
                incident.SetApartmentCount(clock, Operator(c.Operator), c.BuildingId, c.FloorOrdinal, c.Count);
                break;
            case RemoveDwellingsCommand c:
                incident.RemoveDwellings(clock, Operator(c.Operator), c.BuildingId, c.FloorOrdinal, c.ApartmentNumbers);
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(command),
                    $"Unbekannter Befehl: {command.GetType().Name}");
        }

        return null;
    }

    // The body is a peer's JSON, which is not nullable-checked: a null list or element becomes an
    // ArgumentException (a clean 400) instead of a NullReferenceException (a 500).
    private static List<(string Text, bool IsMandatory)> ToSeedItems(IReadOnlyList<ChecklistSeedItemDto>? items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items
            .Select(i => i is null
                ? throw new ArgumentException("Ein Checklistenpunkt fehlt.", nameof(items))
                : (i.Text, i.IsMandatory))
            .ToList();
    }

    private static SessionOperator Operator(OperatorDto dto) => new(dto.Name, dto.CallSign);

    // Both null takes a mark off the Lagekarte. Anything else has to be a position on the globe: a
    // half-given or impossible coordinate is refused like any other bad command, never read as "off".
    // A sign always stands somewhere: missing coordinates are no removal but a bad command.
    private static GeoPoint RequiredPosition(double? latitude, double? longitude) =>
        GeoPoint.TryCreate(latitude, longitude) ?? throw new ArgumentException("Ungültige Koordinaten.", nameof(latitude));

    // One bad point refuses the whole line: a corner left out would draw a different Lage.
    private static List<GeoPoint> Positions(IReadOnlyList<GeoPointDto?> points) =>
        points.Select(p => RequiredPosition(p?.Latitude, p?.Longitude)).ToList();

    private static GeoPoint? Position(double? latitude, double? longitude) =>
        latitude is null && longitude is null
            ? null
            : GeoPoint.TryCreate(latitude, longitude)
                ?? throw new ArgumentException("Ungültige Koordinaten.", nameof(latitude));

    // The same rule for a sign's offset: both null is the default place, anything else has to be in range.
    private static LabelOffset? Offset(double? dx, double? dy) =>
        dx is null && dy is null
            ? null
            : LabelOffset.TryCreate(dx, dy)
                ?? throw new ArgumentException("Ungültiger Versatz.", nameof(dx));

    // A peer's list, capped before anything is built from it: more than eight values, or one gas
    // named twice, is a malformed command and is refused as one (ArgumentException, which the host
    // turns into a 400). Incident.RecordCoValues checks the ids against the Einsatz's own list.
    private static Dictionary<Guid, decimal?> GasValues(IReadOnlyList<GasValueDto>? values)
    {
        if (values is null || values.Count > GasDefinition.MaxCount)
        {
            throw new ArgumentOutOfRangeException(nameof(values), $"Höchstens {GasDefinition.MaxCount} Messgase.");
        }

        var result = new Dictionary<Guid, decimal?>();
        foreach (var value in values)
        {
            if (value is null || !result.TryAdd(value.GasId, value.Value))
            {
                throw new ArgumentException("Messgas doppelt oder leer.", nameof(values));
            }
        }

        return result;
    }

    // Every edit of an entry keeps a copy of the Von and An it replaced, and WithEdit lets an
    // unchanged pair through uncapped, so a peer's entry is capped when it arrives. A line the app
    // wrote is exempt: it carries a Trupp call sign, which is not capped where it is entered, and it
    // is never editable, so nothing copies it. The local dock caps the same fields in the view.
    private static void RequirePartiesWithinCap(EtbDirection direction, string? from, string? to)
    {
        if (EtbDirections.IsAppWritten(direction))
        {
            return;
        }

        RequireWithinCap(from, nameof(from));
        RequireWithinCap(to, nameof(to));

        static void RequireWithinCap(string? party, string paramName)
        {
            if (party?.Trim().Length > EtbEntry.MaxPartyLength)
            {
                throw new ArgumentException($"Von/An ist länger als das Limit von {EtbEntry.MaxPartyLength} Zeichen.", paramName);
            }
        }
    }
}
