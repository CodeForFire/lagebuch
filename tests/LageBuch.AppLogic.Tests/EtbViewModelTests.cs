using System.Collections.Specialized;
using LageBuch.AppLogic.ViewModels;
using LageBuch.Domain;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Tasks;
using LageBuch.Persistence.MasterData;
using LageBuch.Sync;

namespace LageBuch.AppLogic.Tests;

public class EtbViewModelTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 22, 9, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void AddEntry_appends_to_journal_and_clears_input_and_fires_onchanged()
    {
        var changes = 0;
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => changes++)
        {
            NewText = "Lagemeldung",
            NewFrom = "ILS",
        };

        Assert.True(vm.AddEntryCommand.CanExecute(null));
        vm.AddEntryCommand.Execute(null);

        // Journal[0] / Entries[^1] is the automatic "Einsatz begonnen" entry from StartNew;
        // the grid is newest-first, so the manual entry lands at the top.
        Assert.Equal(2, session.Incident.Journal.Count);
        Assert.Equal("Lagemeldung", session.Incident.Journal[^1].Text);
        Assert.Equal("Lagemeldung", vm.Entries[0].Text);
        Assert.Equal(string.Empty, vm.NewText);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void AddEntry_disabled_when_text_blank()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "  " };

        Assert.True(vm.AddEntryCommand.CanExecute(null)); // the press is the question (#412)
        vm.AddEntryCommand.Execute(null);

        Assert.Equal(ValidationMessages.Required, vm.NewTextError);
        Assert.Single(session.Incident.Journal); // only the automatic "Einsatz begonnen" entry

        vm.NewText = "Lagemeldung";
        Assert.Null(vm.NewTextError); // fixed as it is typed, without a second press
    }

    [Fact]
    public void An_added_entry_leaves_the_dock_quiet_for_the_next_one()
    {
        var vm = NewVm();
        vm.AddEntryCommand.Execute(null); // provokes the message
        vm.NewText = "Lagemeldung";

        vm.AddEntryCommand.Execute(null);

        Assert.Equal(string.Empty, vm.NewText);
        Assert.Null(vm.NewTextError);
    }

    [Fact]
    public void ReadOnly_session_disables_add()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        session.Close();
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "x" };

        Assert.True(vm.IsReadOnly);
        Assert.False(vm.AddEntryCommand.CanExecute(null));
    }

    // A real Einsatz showed the RICHTUNG picker was never worth the keystroke, so the dock no
    // longer asks. The domain still wants a direction, and Internal is the neutral one: it is
    // never shown, and it keeps the entry editable and visible under the hide-system filter.
    [Fact]
    public void Manually_added_entries_are_stored_as_internal()
    {
        var created = new List<string>();
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, (text, _) => created.Add(text));

        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        vm.NewText = "Wasserversorgung prüfen";
        vm.AddEntryAndCreateTaskCommand.Execute(null);

        Assert.Equal(
            new[] { EtbDirection.Internal, EtbDirection.Internal },
            session.Incident.Journal.Skip(1).Select(e => e.Direction));
        Assert.All(vm.Entries, e => Assert.True(e.IsEditable));
        Assert.Equal(new[] { "Wasserversorgung prüfen" }, created);
    }

    // #972 reverses #424's always-visible default: measurement lines filled the journal, so the
    // ETB opens with them hidden, behind their own checkbox rather than the System one.
    [Fact]
    public void Measurement_entries_are_hidden_by_default_and_shown_when_unchecked()
    {
        var (session, vm) = WithGasmessung();
        Assert.True(vm.HideMeasurementEntries);
        vm.NewText = "Lage erhalten";
        vm.AddEntryCommand.Execute(null);

        Assert.DoesNotContain(Texts(vm), t => t.Contains("45 ppm", StringComparison.Ordinal));
        Assert.Contains("Lage erhalten", Texts(vm));

        vm.HideMeasurementEntries = false;

        Assert.Contains(Texts(vm), t => t.Contains("45 ppm", StringComparison.Ordinal));
        Assert.Equal(session.Incident.Journal.Count(e => e.Direction != EtbDirection.System), vm.Entries.Count);
    }

    // The two checkboxes are independent: each takes its own kind of line and leaves the other.
    [Fact]
    public void The_measurement_and_system_filters_hide_their_own_lines_independently()
    {
        var (_, vm) = WithGasmessung();

        vm.HideMeasurementEntries = false;
        Assert.Contains(Texts(vm), t => t.StartsWith("Gasmessung", StringComparison.Ordinal));
        Assert.DoesNotContain(Texts(vm), t => t.Contains("Einsatz begonnen", StringComparison.Ordinal));

        vm.HideMeasurementEntries = true;
        vm.HideSystemEntries = false;
        Assert.DoesNotContain(Texts(vm), t => t.StartsWith("Gasmessung", StringComparison.Ordinal));
        Assert.Contains(Texts(vm), t => t.Contains("Einsatz begonnen", StringComparison.Ordinal));

        vm.HideMeasurementEntries = false;
        Assert.Contains(Texts(vm), t => t.StartsWith("Gasmessung", StringComparison.Ordinal));
        Assert.Contains(Texts(vm), t => t.Contains("Einsatz begonnen", StringComparison.Ordinal));
    }

    [Fact]
    public void A_measurement_recorded_while_the_filter_is_on_stays_hidden()
    {
        var (session, vm) = WithGasmessung();

        session.RecordCoValue(session.Incident.Buildings[0].Id, 0, 2, 80);

        Assert.DoesNotContain(Texts(vm), t => t.Contains("80 ppm", StringComparison.Ordinal));
        vm.HideMeasurementEntries = false;
        Assert.Contains(Texts(vm), t => t.Contains("80 ppm", StringComparison.Ordinal));
    }

    [Fact]
    public void Nur_lagemeldungen_still_narrows_with_measurements_shown()
    {
        var (session, vm) = WithSentLagemeldung();
        session.AddCoBuilding("Haus A", 2, 3);
        session.RecordCoValue(session.Incident.Buildings[0].Id, 0, 1, 45);
        vm.HideMeasurementEntries = false;

        vm.ShowOnlySituationReports = true;

        Assert.Equal("LM 1", Assert.Single(vm.Entries).SituationReportLabel);
    }

    // An older file wrote "Kartenebene importiert/entfernt" as a Measurement; it is bookkeeping,
    // so it follows "Systemmeldungen ausblenden" and never "Messwerte ausblenden".
    [Fact]
    public void A_kartenebene_line_from_an_older_file_is_filtered_as_a_system_line()
    {
        var clock = new FixedClock(T0);
        var store = new FakeStore();
        var legacy = EtbEntry.Rehydrate(Guid.NewGuid(), T0, EtbDirection.Measurement, "Kartenebene importiert: prognose", "Müller", null, null);
        var human = EtbEntry.Rehydrate(Guid.NewGuid(), T0.AddMinutes(1), EtbDirection.Internal, "Lage erhalten", "Müller", null, null);
        var incident = Incident.Rehydrate(
            Guid.NewGuid(), T0, IncidentState.Open, null, null, null, null, null, null, null, [], [legacy, human], [], [], [], [], [], [], [], [], [], []);
        store.Save("/x.lagebuch", incident);
        var session = LocalIncidentSession.Open(store, clock, "/x.lagebuch", new SessionOperator("Müller"));
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { HideMeasurementEntries = false };

        Assert.DoesNotContain("Kartenebene importiert: prognose", Texts(vm));
        Assert.Contains("Lage erhalten", Texts(vm));

        vm.HideSystemEntries = false;
        vm.HideMeasurementEntries = true;

        Assert.Contains("Kartenebene importiert: prognose", Texts(vm));
    }

    private static (LocalIncidentSession Session, EtbViewModel Vm) WithGasmessung()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        session.AddCoBuilding("Haus A", 2, 3);
        session.RecordCoValue(session.Incident.Buildings[0].Id, 0, 1, 45);
        return (session, vm);
    }

    private static List<string> Texts(EtbViewModel vm) => vm.Entries.Select(e => e.Text).ToList();

    [Fact]
    public void Measurement_entries_are_not_editable()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { HideMeasurementEntries = false };

        session.AddCoBuilding("Haus A", 2, 3);
        session.RecordCoValue(session.Incident.Buildings[0].Id, 0, 1, 45);

        var row = vm.Entries.First(e => e.DirectionValue == EtbDirection.Measurement);
        Assert.False(row.IsEditable);
    }

    [Fact]
    public void HideSystemEntries_defaults_to_true()
    {
        // A fresh incident's journal should not open showing the "Einsatz begonnen" trace (#223).
        Assert.True(NewVm().HideSystemEntries);
    }

    [Fact]
    public void HideSystemEntries_hides_system_rows_and_keeps_human_rows()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());

        // StartNew logs "Einsatz begonnen" (System); add one human entry.
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "Lagemeldung" };
        vm.AddEntryCommand.Execute(null);

        // Hidden by default (#223): only the human entry shows until toggled off.
        var only = Assert.Single(vm.Entries);
        Assert.Equal("Lagemeldung", only.Text);
        Assert.Equal(EtbDirection.Internal, only.DirectionValue);

        vm.HideSystemEntries = false;
        Assert.Equal(2, vm.Entries.Count);

        // Toggling back hides the System row again.
        vm.HideSystemEntries = true;
        only = Assert.Single(vm.Entries);
        Assert.Equal("Lagemeldung", only.Text);
    }

    [Fact]
    public void Toggling_the_system_filter_never_resets_the_entries()
    {
        // A Reset takes the grid's selected row and focus with it (#542, as #294 elsewhere).
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "Erste" };
        vm.AddEntryCommand.Execute(null);
        session.Incident.AddForceUnit(clock, session.Operator!, "FFB", 6);
        vm.NewText = "Zweite";
        vm.AddEntryCommand.Execute(null);
        var human = vm.Entries.ToList();
        var resets = 0;
        vm.Entries.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                resets++;
            }
        };

        vm.HideSystemEntries = false;
        Assert.Equal(4, vm.Entries.Count);
        Assert.Equal(["Zweite", "Erste"], vm.Entries.Where(r => r.DirectionValue != EtbDirection.System).Select(r => r.Text));
        vm.HideSystemEntries = true;

        Assert.Equal(0, resets);
        Assert.Equal(human, vm.Entries);
    }

    [Fact]
    public void System_entry_added_while_filtering_stays_hidden_but_human_entry_appears()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        vm.HideSystemEntries = true;
        Assert.Empty(vm.Entries); // the "Einsatz begonnen" System row is hidden

        // A unit is added elsewhere -> a System entry reaches the journal.
        session.Incident.AddForceUnit(clock, session.Operator!, "FFB", 6);
        vm.Sync();
        Assert.Empty(vm.Entries); // still hidden

        // A human entry, by contrast, shows immediately.
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var only = Assert.Single(vm.Entries);
        Assert.Equal("Lagemeldung", only.Text);
    }

    [Fact]
    public void CallSignOptions_reflects_the_Funkrufnamen_master_data()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());

        // Callsign suggestions derive from the vehicles and the roster's callsigns.
        var masterData = MasterDataSet.Empty with
        {
            Vehicles = new[] { new Vehicle("FFB Wache 1", "FFB 1/40/1", 9) },
            Personnel = new[] { new Person("Mustermann", "Max", "ZF", "Land 1", null) },
        };

        var vm = new EtbViewModel(session, clock, masterData, () => { });

        Assert.Equal(new[] { "FFB 1/40/1", "Land 1" }, vm.CallSignOptions);
    }

    [Fact]
    public void BeginEdit_populates_EditText_and_EditingEntry()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];

        row.BeginEditCommand.Execute(null);

        Assert.Same(row, vm.EditingEntry);
        Assert.Equal("Lagemeldung", vm.EditText);
        Assert.True(vm.IsEditing);
    }

    [Fact]
    public void BeginEdit_populates_EditFrom_and_EditTo_with_the_entrys_von_and_an()
    {
        using var vm = NewVm();
        vm.NewFrom = "Florian 1/44";
        vm.NewTo = "ELW 1";
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);

        vm.Entries[0].BeginEditCommand.Execute(null);

        Assert.Equal("Florian 1/44", vm.EditFrom);
        Assert.Equal("ELW 1", vm.EditTo);
    }

    [Fact]
    public void SaveEdit_writes_the_edited_von_and_an_onto_the_same_row()
    {
        using var vm = NewVm();
        vm.NewFrom = "Florian 1/44";
        vm.NewTo = "ELW 1";
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        var changedProperties = new List<string?>();
        row.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);
        row.BeginEditCommand.Execute(null);
        vm.EditFrom = "Florian 1/46";
        vm.EditTo = string.Empty;

        vm.SaveEditCommand.Execute(null);

        Assert.Same(row, Assert.Single(vm.Entries, e => e.Id == row.Id));
        Assert.Equal("Florian 1/46", row.From);
        Assert.Null(row.To);
        Assert.Equal("Lagemeldung", row.Text);
        Assert.True(row.WasEdited);
        Assert.Equal("Florian 1/44", Assert.Single(row.Edits).PreviousFrom);
        Assert.Contains(nameof(EtbEntryRow.From), changedProperties);
        Assert.Contains(nameof(EtbEntryRow.To), changedProperties);
        Assert.Contains(nameof(EtbEntryRow.HistoryLines), changedProperties);
        Assert.Null(vm.EditFrom);
        Assert.Null(vm.EditTo);
    }

    [Fact]
    public void Saving_an_entry_with_nothing_changed_still_closes_the_panel()
    {
        // An unchanged save writes no edit, so no Sync closes the panel for it: SaveEdit has to.
        using var vm = NewVm();
        vm.NewFrom = "Florian 1/44";
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        row.BeginEditCommand.Execute(null);

        vm.SaveEditCommand.Execute(null);

        Assert.False(vm.IsEditing);
        Assert.Null(vm.EditFrom);
        Assert.False(row.WasEdited);
    }

    [Fact]
    public void The_verlauf_names_the_prior_von_and_an_of_an_edit_that_changed_them()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        using var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { })
        {
            NewFrom = "Florian 1/44",
            NewText = "Lage",
        };
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];

        session.EditJournalEntry(row.Id, "Lage korrigiert", row.From, row.To);
        session.EditJournalEntry(row.Id, "Lage korrigiert", "Florian 1/46", null);

        var by = Assert.Single(row.Edits.Select(e => e.EditedBy).Distinct());
        Assert.Equal(
            [
                $"{Formatting.Timestamp(T0)}: „Lage“ ({by})",
                $"{Formatting.Timestamp(T0)}: Von Florian 1/44 an —, „Lage korrigiert“ ({by})",
            ],
            row.HistoryLines);
    }

    [Fact]
    public void Opening_and_closing_the_edit_panel_tells_the_Save_button_to_recheck()
    {
        // A bound button reads CanExecute once and then only on CanExecuteChanged, so a live
        // CanExecute alone would not have caught Save staying grey in the field (#467).
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var raised = 0;
        vm.SaveEditCommand.CanExecuteChanged += (_, _) => raised++;

        vm.Entries[0].BeginEditCommand.Execute(null);

        Assert.True(raised > 0);
        Assert.True(vm.SaveEditCommand.CanExecute(null));

        raised = 0;
        vm.CancelEditCommand.Execute(null);

        Assert.True(raised > 0);
        Assert.False(vm.SaveEditCommand.CanExecute(null));
    }

    [Fact]
    public void SaveEdit_writes_through_and_clears_edit_state()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        vm.Entries[0].BeginEditCommand.Execute(null);
        vm.EditText = "Lagemeldung korrigiert";

        Assert.True(vm.SaveEditCommand.CanExecute(null));
        vm.SaveEditCommand.Execute(null);

        Assert.False(vm.IsEditing);
        Assert.Equal(string.Empty, vm.EditText);

        // A save also appends a System trace of the correction (security review, #73), so the
        // edited row is no longer necessarily Entries[0] -- find it by its new text instead.
        var row = Assert.Single(vm.Entries, e => e.Text == "Lagemeldung korrigiert");
        Assert.True(row.WasEdited);
    }

    [Fact]
    public void SaveEdit_names_the_emptied_entry_rather_than_going_grey()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        vm.Entries[0].BeginEditCommand.Execute(null);

        vm.EditText = "   ";
        Assert.True(vm.SaveEditCommand.CanExecute(null));
        vm.SaveEditCommand.Execute(null);

        Assert.Equal(ValidationMessages.Required, vm.EditTextError);
        Assert.True(vm.IsEditing); // the panel stays open on the emptied field
        Assert.Null(vm.NewTextError); // the dock above it is a different form and stays quiet
    }

    [Fact]
    public void SaveEdit_is_still_impossible_with_no_entry_being_edited()
    {
        var vm = NewVm();

        // Not an input rule: with no panel open there is no field to name, so the command stays
        // genuinely unavailable rather than becoming a press that explains itself.
        Assert.False(vm.IsEditing);
        Assert.False(vm.SaveEditCommand.CanExecute(null));
    }

    [Fact]
    public void CancelEdit_clears_edit_state_without_writing_through()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        vm.Entries[0].BeginEditCommand.Execute(null);
        vm.EditText = "Verworfen";

        vm.CancelEditCommand.Execute(null);

        Assert.False(vm.IsEditing);
        Assert.Equal("Lagemeldung", vm.Entries[0].Text);
        Assert.False(vm.Entries[0].WasEdited);
    }

    [Fact]
    public void CanEdit_is_false_for_System_entries()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { HideSystemEntries = false };

        // The automatic "Einsatz begonnen" entry from StartNew is the only row at this point.
        var systemRow = Assert.Single(vm.Entries);
        Assert.Equal(EtbDirection.System, systemRow.DirectionValue);

        Assert.False(systemRow.IsEditable);
        Assert.False(systemRow.BeginEditCommand.CanExecute(null));
    }

    [Fact]
    public void ReadOnly_session_disables_editing()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        session.AddJournalEntry(EtbDirection.Incoming, "Lagemeldung");
        session.Close();
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });

        var row = Assert.Single(vm.Entries, r => r.Text == "Lagemeldung");
        Assert.False(row.BeginEditCommand.CanExecute(null));
    }

    /// <summary>
    /// Viewing an edited entry's history must not require edit permission -- a closed incident's
    /// history is exactly the case where it matters most (security review, #73).
    /// </summary>
    [Fact]
    public void History_stays_viewable_on_a_read_only_session()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var entry = session.Incident.AddJournalEntry(clock, session.Operator!, EtbDirection.Incoming, "Lagemeldung");
        session.Incident.EditJournalEntry(clock, session.Operator!, entry.Id, "Lagemeldung korrigiert", entry.From, entry.To);
        session.Close();
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });

        var row = Assert.Single(vm.Entries, r => r.Text == "Lagemeldung korrigiert");
        Assert.True(row.WasEdited);
        Assert.False(row.BeginEditCommand.CanExecute(null)); // still can't edit
        Assert.True(row.ShowHistoryCommand.CanExecute(null)); // but can still view the history

        row.ShowHistoryCommand.Execute(null);

        Assert.Same(row, vm.HistoryEntry);
        Assert.Equal("Lagemeldung", Assert.Single(row.Edits).PreviousText);
    }

    [Fact]
    public void ShowHistoryCommand_is_disabled_for_a_never_edited_entry()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);

        var row = Assert.Single(vm.Entries, e => e.Text == "Lagemeldung");

        Assert.False(row.ShowHistoryCommand.CanExecute(null));
    }

    [Fact]
    public void CloseHistory_clears_the_history_selection()
    {
        var vm = NewVm();
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        row.BeginEditCommand.Execute(null);
        vm.EditText = "Korrigiert";
        vm.SaveEditCommand.Execute(null);
        var edited = Assert.Single(vm.Entries, e => e.Text == "Korrigiert");

        edited.ShowHistoryCommand.Execute(null);
        Assert.NotNull(vm.HistoryEntry);

        vm.CloseHistoryCommand.Execute(null);
        Assert.Null(vm.HistoryEntry);
    }

    [Fact]
    public void CreateTaskCommand_is_hidden_when_the_host_offers_no_task_feature()
    {
        var vm = NewVm(); // NewVm passes no createTaskFromEntry delegate
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);

        var row = Assert.Single(vm.Entries, e => e.Text == "Lagemeldung");

        Assert.False(row.CanCreateTask);
        Assert.False(row.CreateTaskCommand.CanExecute(null));
    }

    [Fact]
    public void CreateTaskCommand_invokes_the_delegate_with_the_row_text()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "FFB 12/1"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        string? capturedText = null;
        void CaptureCreateTask(string text) => capturedText = text;

        var vm = new EtbViewModel(
            session,
            clock,
            MasterDataSet.Empty,
            () => { },
            (text, _) => CaptureCreateTask(text))
        { NewText = "Lagemeldung" };
        vm.AddEntryCommand.Execute(null);
        var row = Assert.Single(vm.Entries, e => e.Text == "Lagemeldung");

        Assert.True(row.CanCreateTask);
        row.CreateTaskCommand.Execute(null);

        Assert.Equal("Lagemeldung", capturedText);
    }

    [Fact]
    public void CreateTaskCommand_is_hidden_on_a_readonly_session_even_when_the_host_offers_tasks()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        session.AddJournalEntry(EtbDirection.Incoming, "Lagemeldung");
        session.Close();
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, (_, _) => { });

        var row = Assert.Single(vm.Entries, r => r.Text == "Lagemeldung");
        Assert.False(row.CanCreateTask);
        Assert.False(row.CreateTaskCommand.CanExecute(null));
    }

    // #415: an entry to the Leitstelle is usually the Rückmeldung itself, so the Lagebuchführer is
    // offered the reset rather than left with a header still shouting FÄLLIG.
    [Theory]
    [InlineData("ILS")]
    [InlineData(" ils ")]
    public void An_entry_to_the_dispatch_centre_offers_the_reminder_reset(string to)
    {
        var offers = 0;
        var vm = NewVm(MasterDataSet.Empty, () => offers++);
        vm.NewText = "Lagemeldung: Brand unter Kontrolle";
        vm.NewTo = to;

        vm.AddEntryCommand.Execute(null);

        Assert.Equal(1, offers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("EL")]
    [InlineData("ILS Ffb")]
    public void An_entry_to_anyone_else_offers_nothing(string to)
    {
        var offers = 0;
        var vm = NewVm(MasterDataSet.Empty, () => offers++);
        vm.NewText = "Lagemeldung";
        vm.NewTo = to;

        vm.AddEntryCommand.Execute(null);

        Assert.Equal(0, offers);
    }

    // #400: the match follows the configured name, so an install that says "Kreisleitstelle" gets
    // the offer for that name and not for the Bavarian default.
    [Fact]
    public void The_offer_follows_the_configured_dispatch_centre_name()
    {
        var offers = 0;
        var md = MasterDataSet.Empty with
        {
            Settings = IncidentSettings.Defaults with { DispatchCentreName = "Kreisleitstelle" },
        };
        var vm = NewVm(md, () => offers++);

        vm.NewText = "Lagemeldung";
        vm.NewTo = "ILS";
        vm.AddEntryCommand.Execute(null);
        Assert.Equal(0, offers);

        vm.NewText = "Lagemeldung";
        vm.NewTo = "Kreisleitstelle";
        vm.AddEntryCommand.Execute(null);
        Assert.Equal(1, offers);
    }

    [Fact]
    public void Adding_an_entry_to_the_dispatch_centre_with_a_task_also_offers_the_reset()
    {
        var offers = 0;
        var tasks = new List<string>();
        var vm = NewVm(MasterDataSet.Empty, () => offers++, tasks.Add);
        vm.NewText = "Lagemeldung";
        vm.NewTo = "ILS";

        vm.AddEntryAndCreateTaskCommand.Execute(null);

        Assert.Equal(1, offers);
        Assert.Single(tasks);
    }

    // The offer comes after the entry is in the journal, so confirming it never races the entry.
    [Fact]
    public void The_offer_is_made_after_the_entry_is_written()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var journalCountAtOffer = -1;
        var vm = new EtbViewModel(
            session, clock, MasterDataSet.Empty, () => { }, offerReminderReset: () => journalCountAtOffer = session.Incident.Journal.Count)
        {
            NewText = "Lagemeldung",
            NewTo = "ILS",
        };

        vm.AddEntryCommand.Execute(null);

        Assert.Equal(2, journalCountAtOffer); // "Einsatz begonnen" + the new entry
    }

    [Fact]
    public void An_edit_updates_the_row_in_place_so_the_grid_keeps_its_selection()
    {
        // #529: replacing the row instance is a Replace on Entries, and the DataGrid drops the
        // selection of an item it no longer sees. The edit must reach the same instance instead.
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "Lagemeldung" };
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        var changedProperties = new List<string?>();
        row.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);
        var nonAdds = new List<NotifyCollectionChangedAction>();
        vm.Entries.CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Add)
            {
                nonAdds.Add(e.Action);
            }
        };

        // Straight through the session, as an edit from another device arrives: Changed -> Sync.
        session.EditJournalEntry(row.Id, "Lagemeldung korrigiert", row.From, row.To);

        Assert.Empty(nonAdds);
        Assert.Same(row, Assert.Single(vm.Entries, e => e.Id == row.Id));
        Assert.Equal("Lagemeldung korrigiert", row.Text);
        Assert.True(row.WasEdited);
        Assert.Single(row.Edits);
        Assert.Contains(nameof(EtbEntryRow.Text), changedProperties);
        Assert.True(row.ShowHistoryCommand.CanExecute(null)); // the first edit enables the history
    }

    [Fact]
    public void An_open_history_follows_a_later_edit_of_its_entry()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "Lagemeldung" };
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        session.EditJournalEntry(row.Id, "Lagemeldung korrigiert", row.From, row.To);
        row.ShowHistoryCommand.Execute(null);

        session.EditJournalEntry(row.Id, "Lagemeldung nochmals korrigiert", row.From, row.To);

        Assert.Same(row, vm.HistoryEntry);
        Assert.Equal(2, vm.HistoryEntry!.Edits.Count);
    }

    [Fact]
    public void An_edit_from_elsewhere_closes_the_editor_open_on_that_entry()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewText = "Lagemeldung" };
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        row.BeginEditCommand.Execute(null);
        vm.EditText = "halb getippt";

        session.EditJournalEntry(row.Id, "Lagemeldung korrigiert", row.From, row.To); // another device saved first

        Assert.False(vm.IsEditing);
        Assert.Equal(string.Empty, vm.EditText);
    }

    [Fact]
    public void A_text_correction_keeps_a_von_another_device_changed_before_its_snapshot_arrived()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        using var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewFrom = "Florian 1/44", NewText = "Lage" };
        vm.AddEntryCommand.Execute(null);
        var row = vm.Entries[0];
        row.BeginEditCommand.Execute(null);

        // The host has applied another device's correction; this device has not seen it yet.
        var op = Assert.IsType<SessionOperator>(session.Operator);
        session.Incident.EditJournalEntry(clock, op, row.Id, "Lage", "Florian 1/46", null);
        vm.EditText = "Lage korrigiert";
        vm.SaveEditCommand.Execute(null);

        var entry = session.Incident.Journal.Single(e => e.Id == row.Id);
        Assert.Equal("Lage korrigiert", entry.Text);
        Assert.Equal("Florian 1/46", entry.From);
    }

    [Fact]
    public void Emptying_von_in_the_editor_clears_it()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        using var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }) { NewFrom = "Florian 1/44", NewText = "Lage" };
        vm.AddEntryCommand.Execute(null);
        vm.Entries[0].BeginEditCommand.Execute(null);

        vm.EditFrom = null;
        vm.SaveEditCommand.Execute(null);

        Assert.Null(session.Incident.Journal.Single(e => e.Text == "Lage").From);
    }

    [Fact]
    public void A_batch_of_new_entries_lands_newest_first_and_in_order()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        for (var i = 1; i <= 5; i++)
        {
            session.AddJournalEntry(EtbDirection.Internal, $"vorher {i}");
        }

        // The first Sync renders a five-entry tail at once, as joining mid-Einsatz does.
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        Assert.Equal(["vorher 5", "vorher 4", "vorher 3", "vorher 2", "vorher 1"], vm.Entries.Select(e => e.Text));

        // A second batch reaching the journal between two Syncs, as a snapshot does: the domain
        // call bypasses the session, so Changed does not fire per entry.
        for (var i = 1; i <= 3; i++)
        {
            session.Incident.AddJournalEntry(clock, session.Operator!, EtbDirection.Internal, $"danach {i}", null, null);
        }

        vm.Sync();

        Assert.Equal(
            ["danach 3", "danach 2", "danach 1", "vorher 5", "vorher 4", "vorher 3", "vorher 2", "vorher 1"],
            vm.Entries.Select(e => e.Text));
    }

    [Fact]
    public void Toggling_the_System_filter_keeps_newest_first()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        session.AddJournalEntry(EtbDirection.Internal, "erste");
        session.AddJournalEntry(EtbDirection.Internal, "zweite");
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });

        vm.HideSystemEntries = false;
        Assert.Equal(["zweite", "erste", "Einsatz begonnen"], vm.Entries.Select(e => e.Text));

        vm.HideSystemEntries = true;
        Assert.Equal(["zweite", "erste"], vm.Entries.Select(e => e.Text));
    }

    // #540: the view refocuses on EntrySubmitted -- EINTRAG after an add, the invalid field after a
    // refusal. "Hinzufügen & Aufgabe" hands over to the task dialog, which owns focus from there.
    [Fact]
    public void Submitting_reports_whether_the_entry_was_added()
    {
        var vm = NewVm();
        var outcomes = new List<bool>();
        vm.EntrySubmitted += (_, e) => outcomes.Add(e.Added);

        vm.AddEntryCommand.Execute(null); // no text: refused
        vm.NewText = "Lagemeldung";
        vm.AddEntryCommand.Execute(null);

        Assert.Equal(new[] { false, true }, outcomes);
    }

    [Fact]
    public void Adding_with_a_task_reports_only_a_refusal()
    {
        var vm = NewVm(MasterDataSet.Empty, () => { }, _ => { });
        var outcomes = new List<bool>();
        vm.EntrySubmitted += (_, e) => outcomes.Add(e.Added);

        vm.AddEntryAndCreateTaskCommand.Execute(null); // no text: refused, focus goes to EINTRAG
        vm.NewText = "Wasserversorgung prüfen";
        vm.AddEntryAndCreateTaskCommand.Execute(null); // the task dialog takes focus

        Assert.Equal(new[] { false }, outcomes);
    }

    private static LocalIncidentSession NewSession(FixedClock clock) => TestSession.StartNew(
        new FakeStore(),
        clock,
        new SessionOperator("Müller", "FFB 12/1"),
        "/x.lagebuch",
        Array.Empty<(string, bool)>(),
        Array.Empty<(string, bool)>());

    private static EtbViewModel NewVm(MasterDataSet masterData, Action offerReminderReset, Action<string>? createTask = null)
    {
        var clock = new FixedClock(T0);
        return new EtbViewModel(
            NewSession(clock), clock, masterData, () => { }, createTask is null ? null : (text, _) => createTask(text), offerReminderReset);
    }

    private static EtbViewModel NewVm()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller"),
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        return new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
    }

    [Fact]
    public void Hinzufuegen_und_aufgabe_hands_the_dialog_the_new_entrys_id()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        Guid? handed = null;
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, (_, id) => handed = id)
        {
            NewText = "Stromleitung hängt tief",
        };

        vm.AddEntryAndCreateTaskCommand.Execute(null);

        Assert.Equal(session.Incident.Journal[^1].Id, handed);
    }

    [Fact]
    public void A_rows_create_task_icon_hands_the_dialog_that_rows_id()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var entryId = session.AddJournalEntry(EtbDirection.Incoming, "Stromleitung hängt tief");
        Guid? handed = null;
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, (_, id) => handed = id);

        vm.Entries.Single(r => r.Id == entryId).CreateTaskCommand.Execute(null);

        Assert.Equal(entryId, handed);
    }

    [Fact]
    public void The_badge_counts_the_aufgaben_from_an_entry_and_follows_their_completion()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var entryId = session.AddJournalEntry(EtbDirection.Incoming, "Stromleitung hängt tief");
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        var row = vm.Entries.Single(r => r.Id == entryId);
        Assert.False(row.HasTasks);
        Assert.Equal(string.Empty, row.TaskBadge);

        session.AddTask("EVU informieren", null, TaskImportance.High, TaskUrgency.High, 5, entryId);
        Assert.True(row.HasTasks);
        Assert.Equal("1 Aufgabe · 1 offen", row.TaskBadge);
        Assert.True(row.HasOpenTasks);

        session.AddTask("Bereich absperren", null, TaskImportance.High, TaskUrgency.High, 5, entryId);
        session.SetTaskCompleted(session.Incident.Tasks[0].Id, true);
        Assert.Equal("2 Aufgaben · 1 offen", row.TaskBadge);

        session.SetTaskCompleted(session.Incident.Tasks[1].Id, true);
        Assert.Equal("2 Aufgaben · erledigt", row.TaskBadge);
        Assert.False(row.HasOpenTasks);
    }

    [Fact]
    public void The_badge_asks_the_workspace_to_show_that_entrys_aufgaben()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var entryId = session.AddJournalEntry(EtbDirection.Incoming, "Stromleitung hängt tief");
        Guid? shown = null;
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, showTasksFrom: id => shown = id);
        var row = vm.Entries.Single(r => r.Id == entryId);
        Assert.False(row.ShowTasksCommand.CanExecute(null)); // nothing to show yet

        session.AddTask("EVU informieren", null, TaskImportance.High, TaskUrgency.High, 5, entryId);
        Assert.True(row.ShowTasksCommand.CanExecute(null));
        row.ShowTasksCommand.Execute(null);

        Assert.Equal(entryId, shown);
    }

    [Fact]
    public void A_moved_count_raises_every_badge_property_and_an_unmoved_one_raises_nothing()
    {
        var clock = new FixedClock(T0);
        var session = NewSession(clock);
        var entryId = session.AddJournalEntry(EtbDirection.Incoming, "Stromleitung hängt tief");
        var vm = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        var row = vm.Entries.Single(r => r.Id == entryId);
        var raised = new List<string?>();
        var canExecuteChanged = 0;
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        row.ShowTasksCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        // Only the total moves; the open count stays at 0.
        row.SetTaskCounts(1, 0);

        Assert.Equal("1 Aufgabe · erledigt", row.TaskBadge);
        Assert.Equal(
            new[] { nameof(row.TaskCount), nameof(row.OpenTaskCount), nameof(row.HasTasks), nameof(row.HasOpenTasks), nameof(row.TaskBadge) },
            raised);
        Assert.Equal(1, canExecuteChanged);

        raised.Clear();
        row.SetTaskCounts(1, 0);

        Assert.Empty(raised);
        Assert.Equal(1, canExecuteChanged);
    }

    private static (LocalIncidentSession Session, EtbViewModel Vm) WithSentLagemeldung()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "ELW 1"),
            "/x.fwincident",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        session.AddJournalEntry(EtbDirection.Outgoing, "Rückmeldung an ILS", "ELW 1", "ILS");
        session.AddSituationReport("ELW 1", "Blumenstraße 13", "Schuppen im Vollbrand", null, null, null);
        session.SendSituationReport(session.Incident.SituationReports[0].Id, "ILS");
        return (session, new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }));
    }

    [Fact]
    public void A_sent_lagemeldung_carries_its_number_on_its_etb_row()
    {
        var (_, vm) = WithSentLagemeldung();

        var row = Assert.Single(vm.Entries, e => e.SituationReportNumber is not null);
        Assert.Equal("LM 1", row.SituationReportLabel);
        Assert.StartsWith("1. Lagemeldung", row.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_marker_survives_a_correction_of_the_entry_text()
    {
        var (session, vm) = WithSentLagemeldung();
        var report = vm.Entries.Single(e => e.SituationReportNumber is not null);
        var entryId = report.Id;

        session.EditJournalEntry(entryId, "Lagemeldung, berichtigt", report.From, report.To);

        Assert.Equal(1, vm.Entries.Single(e => e.Id == entryId).SituationReportNumber);
    }

    [Fact]
    public void Nur_lagemeldungen_shows_only_the_sent_reports_and_switching_it_off_brings_the_rest_back()
    {
        var (_, vm) = WithSentLagemeldung();
        var before = vm.Entries.Count;

        vm.ShowOnlySituationReports = true;

        Assert.Equal("LM 1", Assert.Single(vm.Entries).SituationReportLabel);

        vm.ShowOnlySituationReports = false;

        Assert.Equal(before, vm.Entries.Count);
    }

    [Fact]
    public void A_lagemeldung_sent_while_the_filter_is_on_appears_in_the_filtered_journal()
    {
        var (session, vm) = WithSentLagemeldung();
        vm.ShowOnlySituationReports = true;

        session.AddSituationReport("ELW 1", null, "Feuer aus", null, null, null);
        session.SendSituationReport(session.Incident.SituationReports[1].Id, "ILS");

        Assert.Equal(["LM 2", "LM 1"], vm.Entries.Select(e => e.SituationReportLabel));
    }

    // A joined client: the journal entry can arrive in one snapshot and the report's link to it in
    // the next. The marker has to catch up on the row that is already there.
    // The session holds an unsent draft; the two incidents are what the host's send looks like,
    // first without the report's link to its entry, then with it.
    private static (SnapshotRoundTrippingSession Session, Incident Unlinked, Incident Linked) SentLagemeldungInTwoSteps()
    {
        var clock = new FixedClock(T0);
        var op = new SessionOperator("Müller", "ELW 1");
        var source = TestSession.StartNew(
            new FakeStore(),
            clock,
            op,
            "/x.lagebuch",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        source.AddJournalEntry(EtbDirection.Outgoing, "Rückmeldung an ILS", "ELW 1", "ILS");
        source.AddSituationReport("ELW 1", "Blumenstraße 13", "Schuppen im Vollbrand", null, null, null);
        var session = new SnapshotRoundTrippingSession(source);

        // The host sends on its own copy; this session hears nothing until Replace.
        var host = SnapshotMapper.FromSnapshot(SnapshotMapper.ToSnapshot(source.Incident));
        host.SendSituationReport(clock, op, host.SituationReports[0].Id, "ILS");
        var linked = SnapshotMapper.ToSnapshot(host);
        var unlinked = linked with
        {
            SituationReports = linked.SituationReports!.Select(r => r with { EtbEntryId = null }).ToList(),
        };
        return (session, SnapshotMapper.FromSnapshot(unlinked), SnapshotMapper.FromSnapshot(linked));
    }

    [Fact]
    public void A_lagemeldung_linked_in_a_later_snapshot_is_marked_on_the_row_already_there()
    {
        var (session, unlinked, linked) = SentLagemeldungInTwoSteps();
        var vm = new EtbViewModel(session, new FixedClock(T0), MasterDataSet.Empty, () => { });
        session.Replace(unlinked);
        var row = vm.Entries.Single(e => e.Text.StartsWith("1. Lagemeldung", StringComparison.Ordinal));
        Assert.Null(row.SituationReportNumber);

        session.Replace(linked);

        Assert.Same(row, vm.Entries.Single(e => e.Id == row.Id));
        Assert.Equal("LM 1", row.SituationReportLabel);
        Assert.Single(vm.Entries, e => e.SituationReportNumber is not null);
    }

    [Fact]
    public void Nur_lagemeldungen_shows_a_row_once_a_later_snapshot_links_it()
    {
        var (session, unlinked, linked) = SentLagemeldungInTwoSteps();
        var vm = new EtbViewModel(session, new FixedClock(T0), MasterDataSet.Empty, () => { });
        session.Replace(unlinked);
        vm.ShowOnlySituationReports = true;
        Assert.Empty(vm.Entries);

        session.Replace(linked);

        Assert.Equal("LM 1", Assert.Single(vm.Entries).SituationReportLabel);
    }

    [Fact]
    public void Linking_a_row_while_the_filter_is_off_leaves_the_list_alone()
    {
        var (session, unlinked, linked) = SentLagemeldungInTwoSteps();
        var vm = new EtbViewModel(session, new FixedClock(T0), MasterDataSet.Empty, () => { });
        session.Replace(unlinked);
        var before = vm.Entries.ToList();
        var changes = 0;
        vm.Entries.CollectionChanged += (_, _) => changes++;

        session.Replace(linked);

        Assert.Equal(before, vm.Entries);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Setting_a_rows_lagemeldung_number_announces_its_label_once()
    {
        var (_, vm) = WithSentLagemeldung();
        var row = vm.Entries.First(e => e.SituationReportNumber is null);
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.SituationReportNumber = 7;
        row.SituationReportNumber = 7;

        Assert.Equal("LM 7", row.SituationReportLabel);
        Assert.Equal(
            [nameof(EtbEntryRow.SituationReportNumber), nameof(EtbEntryRow.SituationReportLabel)],
            changed);
    }

    [Fact]
    public void Buchstabieren_opens_the_helper_only_where_the_workspace_offers_one()
    {
        var clock = new FixedClock(T0);
        var session = TestSession.StartNew(
            new FakeStore(),
            clock,
            new SessionOperator("Müller", "ELW 1"),
            "/x.fwincident",
            Array.Empty<(string, bool)>(),
            Array.Empty<(string, bool)>());
        var opened = 0;

        var without = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { });
        var offered = new EtbViewModel(session, clock, MasterDataSet.Empty, () => { }, openSpellingHelper: () => opened++);
        offered.OpenSpellingHelperCommand.Execute(null);

        Assert.False(without.OpenSpellingHelperCommand.CanExecute(null));
        Assert.True(offered.OpenSpellingHelperCommand.CanExecute(null));
        Assert.Equal(1, opened);
    }
}
