using System.Diagnostics.CodeAnalysis;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using LageBuch.Domain.Etb;
using LageBuch.Domain.Files;
using LageBuch.Domain.Leadership;
using LageBuch.Domain.Map;
using LageBuch.Domain.Tasks;
using LageBuch.Domain.Time;
using LageBuch.Domain.ValueObjects;
using LageBuch.Persistence.Sqlite;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence.Tests;

// #1106: a damaged date or id never hides the rest of the Einsatz, and never goes unmentioned.
public sealed class DamagedIncidentLoadTests : IDisposable
{
    // table, column, the area the Lagebuchführer is told about.
    private static readonly (string Table, string Column, string Area)[] Dates =
    [
        ("incident_meta", "started_at", "Einsatzdaten"),
        ("incident_meta", "closed_at", "Einsatzdaten"),
        ("etb_entries", "timestamp", "ETB"),
        ("etb_entry_edits", "edited_at", "ETB"),
        ("role_assignments", "from_time", "Funktionen"),
        ("role_assignments", "to_time", "Funktionen"),
        ("force_unit_edits", "edited_at", "Kräfte"),
        ("scba_trupps", "registered_at", "Atemschutz"),
        ("scba_trupps", "start_time", "Atemschutz"),
        ("scba_trupps", "withdraw_time", "Atemschutz"),
        ("scba_trupps", "exit_time", "Atemschutz"),
        ("scba_pressure_readings", "reading_time", "Atemschutz"),
        ("audit_events", "at", "Protokoll"),
        ("incident_timers", "cycle_anchor", "Erinnerungen"),
        ("incident_files", "added_at", "Dateien"),
        ("incident_tasks", "created_at", "Aufgaben"),
        ("incident_tasks", "due_at", "Aufgaben"),
        ("incident_tasks", "completed_at", "Aufgaben"),
        ("co_readings", "measured_at", "Gasmessung"),
        ("involved_parties", "created_at", "Beteiligte"),
        ("involved_parties", "whereabouts_at", "Beteiligte"),
        ("situation_reports", "created_at", "Lagemeldungen"),
        ("situation_reports", "sent_at", "Lagemeldungen"),
        ("issued_items", "issued_at", "Ausgabe"),
        ("issued_items", "returned_at", "Ausgabe"),
        ("command_nodes", "dissolved_at", "Führung"),
        ("map_overlays", "imported_at", "Lagekarte"),
        ("map_overlays", "first_time", "Lagekarte"),
        ("map_overlays", "last_time", "Lagekarte"),
        ("map_signs", "placed_at", "Lagekarte"),
        ("map_sketches", "drawn_at", "Lagekarte"),
    ];

    private static readonly (string Table, string Column, string Area)[] Ids =
    [
        ("incident_meta", "id", "Einsatzdaten"),
        ("incident_meta", "lagefuehrung_node_id", "Einsatzdaten"),
        ("checklist_lists", "id", "Checkliste"),
        ("checklist_items", "id", "Checkliste"),
        ("checklist_items", "list_id", "Checkliste"),
        ("etb_entries", "id", "ETB"),
        ("etb_entries", "section_id", "ETB"),
        ("etb_entry_edits", "entry_id", "ETB"),
        ("role_assignments", "id", "Funktionen"),
        ("role_assignments", "node_id", "Funktionen"),
        ("force_units", "id", "Kräfte"),
        ("force_units", "node_id", "Kräfte"),
        ("force_unit_edits", "unit_id", "Kräfte"),
        ("scba_trupps", "id", "Atemschutz"),
        ("scba_trupps", "safety_trupp_id", "Atemschutz"),
        ("scba_trupp_members", "trupp_id", "Atemschutz"),
        ("scba_pressure_readings", "trupp_id", "Atemschutz"),
        ("incident_files", "id", "Dateien"),
        ("incident_tasks", "id", "Aufgaben"),
        ("incident_tasks", "source_entry_id", "Aufgaben"),
        ("co_buildings", "id", "Gasmessung"),
        ("co_gases", "id", "Gasmessung"),
        ("co_dwellings", "id", "Gasmessung"),
        ("co_dwellings", "building_id", "Gasmessung"),
        ("co_readings", "dwelling_id", "Gasmessung"),
        ("co_readings", "gas_id", "Gasmessung"),
        ("involved_parties", "id", "Beteiligte"),
        ("involved_parties", "dwelling_id", "Beteiligte"),
        ("situation_reports", "id", "Lagemeldungen"),
        ("situation_reports", "etb_entry_id", "Lagemeldungen"),
        ("issued_items", "id", "Ausgabe"),
        ("command_nodes", "id", "Führung"),
        ("command_nodes", "parent_id", "Führung"),
        ("map_overlays", "id", "Lagekarte"),
        ("map_overlays", "file_id", "Lagekarte"),
        ("map_signs", "id", "Lagekarte"),
        ("map_sketches", "id", "Lagekarte"),
    ];

    // Named like a date or an id, but nothing Load reads as one: the ids of these child rows are
    // drawn anew on every save.
    private static readonly string[] NeverRead =
        ["etb_entry_edits.id", "force_unit_edits.id", "scba_pressure_readings.id", "co_readings.id"];

    private readonly string _dir = Directory.CreateTempSubdirectory("lagebuch-test-").FullName;

    private string Path_ => Path.Join(_dir, "einsatz.lagebuch");

    public static TheoryData<string, string, string> DamagedDates => Data(Dates);

    public static TheoryData<string, string, string> DamagedIds => Data(Ids);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [MemberData(nameof(DamagedDates))]
    public void An_unreadable_date_costs_no_row_and_names_its_area(string table, string column, string area)
    {
        Save();
        var before = Rows(IncidentRepository.Load(Path_));
        Damage(table, column, "not-a-date");

        var incident = IncidentRepository.Load(Path_);

        Assert.Equal([area], incident.DamagedAreas);
        Assert.Equal(before, Rows(incident));
    }

    [Theory]
    [MemberData(nameof(DamagedIds))]
    public void An_unreadable_id_never_keeps_the_Einsatz_from_opening_and_names_its_area(string table, string column, string area)
    {
        Save();
        Damage(table, column, "kein-guid");

        Assert.Equal([area], IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void A_current_value_whose_gas_id_is_unreadable_is_damage()
    {
        Save();
        Tamper("""UPDATE co_dwellings SET gas_values = '{"kein-guid":"30"}' WHERE id IN (SELECT dwelling_id FROM co_readings);""");

        Assert.Equal(["Gasmessung"], IncidentRepository.Load(Path_).DamagedAreas);
    }

    // #1110: the JSON columns of the Gasmessung. What still reads is kept, entry by entry.
    [Theory]
    [InlineData("co_buildings", "floor_descriptions", "kaputt")]
    [InlineData("co_buildings", "floor_descriptions", "")]
    [InlineData("co_buildings", "floor_descriptions", "[1]")]
    [InlineData("co_buildings", "floor_descriptions", """{"0":5}""")]
    [InlineData("co_buildings", "floor_descriptions", """{"EG":"Laden"}""")]
    [InlineData("co_buildings", "apartment_counts", "kaputt")]
    [InlineData("co_buildings", "apartment_counts", "[1]")]
    [InlineData("co_buildings", "apartment_counts", """{"0":"zwei"}""")]
    [InlineData("co_buildings", "apartment_counts", """{"0":null}""")]
    [InlineData("co_buildings", "apartment_counts", """{"EG":2}""")]
    [InlineData("co_buildings", "apartment_labels", "kaputt")]
    [InlineData("co_buildings", "apartment_labels", "[1]")]
    [InlineData("co_buildings", "apartment_labels", """{"0:1":5}""")]
    [InlineData("co_dwellings", "gas_values", "kaputt")]
    [InlineData("co_dwellings", "gas_values", "[1]")]
    [InlineData("co_dwellings", "gas_values", """{"8f5b6c0e-0000-4000-8000-000000000001":5}""")]
    public void Broken_JSON_in_the_Gasmessung_costs_no_row_and_names_its_area(string table, string column, string json)
    {
        Save();
        var before = Rows(IncidentRepository.Load(Path_));
        Tamper($"UPDATE {table} SET {column} = '{json}';");

        var incident = IncidentRepository.Load(Path_);

        Assert.Equal(["Gasmessung"], incident.DamagedAreas);
        Assert.Equal(before, Rows(incident));
    }

    [Theory]
    [InlineData("floor_descriptions")]
    [InlineData("apartment_counts")]
    [InlineData("apartment_labels")]
    public void A_JSON_null_in_a_Haus_is_not_damage(string column)
    {
        Save();
        Tamper($"UPDATE co_buildings SET {column} = 'null';");

        Assert.Empty(IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void One_broken_entry_leaves_the_others_of_the_Haus_readable()
    {
        Save();
        Tamper(
            """
            UPDATE co_buildings SET
              floor_descriptions = '{"EG":"?","0":"Laden","1":7}',
              apartment_counts = '{"0":"?","1":4}',
              apartment_labels = '{"0:1":"Kiosk","1:1":7}';
            """);

        var building = Assert.Single(IncidentRepository.Load(Path_).Buildings);

        Assert.Equal("Laden", Assert.Single(building.FloorDescriptions).Value);
        Assert.Equal(4, building.ApartmentsFor(1));
        Assert.Equal("Kiosk", Assert.Single(building.ApartmentLabels).Value);
    }

    [Fact]
    public void A_floor_named_twice_keeps_the_Einsatz_opening()
    {
        Save();
        Tamper("""UPDATE co_buildings SET apartment_counts = '{"1":2,"01":4}';""");

        Assert.Equal(4, Assert.Single(IncidentRepository.Load(Path_).Buildings).ApartmentsFor(1));
    }

    // Without its count a floor falls back to the Haus's default, which must not hide a Wohnung.
    [Theory]
    [InlineData(3, 3)]
    [InlineData(30, 30)]
    [InlineData(int.MaxValue, 30)]
    public void A_floor_whose_count_is_unreadable_still_shows_every_recorded_Wohnung(int recorded, int shown)
    {
        Save();
        Tamper($"UPDATE co_buildings SET apartment_counts = 'kaputt'; UPDATE co_dwellings SET apartment_number = {recorded} WHERE floor_ordinal = 0;");

        var building = Assert.Single(IncidentRepository.Load(Path_).Buildings);

        Assert.Equal(shown, building.ApartmentsFor(0));
        Assert.Equal(1, building.ApartmentsFor(1));
    }

    [Fact]
    public void A_floor_whose_count_is_unreadable_has_room_for_its_highest_Wohnung()
    {
        var clock = new Clock();
        var incident = Incident.Start(clock, Op);
        incident.AddCoBuilding(clock, Op, "Haus A", 1, 3);
        IncidentRepository.Save(Path_, incident);
        Tamper("UPDATE co_buildings SET apartment_counts = 'kaputt', apartments_per_floor = 2;");

        Assert.Equal(3, Assert.Single(IncidentRepository.Load(Path_).Buildings).ApartmentsFor(0));
    }

    // The Gasmessung cannot draw a floor with a negative count, so a number alone is not enough.
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(31)]
    public void A_count_no_floor_can_have_is_damage_and_leaves_the_other_floors_theirs(int count)
    {
        Save();
        Tamper($$"""UPDATE co_buildings SET apartment_counts = '{"0":{{count}},"1":30}'; UPDATE co_dwellings SET apartment_number = 3 WHERE floor_ordinal = 0;""");

        var incident = IncidentRepository.Load(Path_);

        Assert.Equal(["Gasmessung"], incident.DamagedAreas);
        var building = Assert.Single(incident.Buildings);
        Assert.Equal((3, 30), (building.ApartmentsFor(0), building.ApartmentsFor(1)));
    }

    [Fact]
    public void The_fewest_and_the_most_Wohnungen_a_floor_can_have_are_not_damage()
    {
        Save();
        Tamper("""UPDATE co_buildings SET apartment_counts = '{"0":1,"1":30}';""");

        Assert.Empty(IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void A_Haus_and_a_Wohnung_with_impossible_numbers_keep_the_damaged_Einsatz_opening()
    {
        Save();
        Tamper("UPDATE co_buildings SET apartment_counts = 'kaputt', apartments_per_floor = -5; UPDATE co_dwellings SET apartment_number = 0;");

        Assert.Equal(["Gasmessung"], IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void A_floor_whose_count_reads_keeps_it_in_a_damaged_Haus()
    {
        Save();
        Tamper("""UPDATE co_buildings SET apartment_counts = '{"0":2,"1":"?"}'; UPDATE co_dwellings SET apartment_number = 3 WHERE floor_ordinal = 0;""");

        Assert.Equal(2, Assert.Single(IncidentRepository.Load(Path_).Buildings).ApartmentsFor(0));
    }

    // Such rows are left over from older files. They must not lock the Einsatz.
    [Fact]
    public void A_Checkliste_row_without_a_list_is_not_damage()
    {
        Save();
        Tamper("UPDATE checklist_items SET list_id = NULL;");

        Assert.Empty(IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void Every_date_and_id_column_of_the_schema_is_covered_above()
    {
        Save();
        var covered = Dates.Concat(Ids).Select(c => $"{c.Table}.{c.Column}").Concat(NeverRead).Order(StringComparer.Ordinal);

        var inSchema = Query(
            """
            SELECT m.name || '.' || c.name FROM sqlite_master m, pragma_table_info(m.name) c
            WHERE m.type = 'table'
              AND (c.name = 'id' OR c.name LIKE '%\_id' ESCAPE '\' OR c.name LIKE '%\_at' ESCAPE '\'
                   OR c.name LIKE '%\_time' ESCAPE '\' OR c.name IN ('at', 'timestamp', 'cycle_anchor'));
            """);

        Assert.Equal(covered, inSchema.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_healthy_file_has_no_damaged_area()
    {
        Save();

        Assert.Empty(IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Fact]
    public void An_unreadable_exit_time_still_means_the_Trupp_is_out()
    {
        Save();
        Damage("scba_trupps", "exit_time", "not-a-date");

        Assert.Contains(IncidentRepository.Load(Path_).ScbaTrupps, t => t.IsReturned && t.ExitTime == UnreadableTime.Value);
    }

    [Theory]
    [InlineData("9999-12-31T23:00:00+00:00")]
    [InlineData("2200-01-01T00:00:00+00:00")]
    [InlineData("1899-12-31T23:59:59+00:00")]
    public void A_date_no_Einsatz_can_have_reads_as_unreadable_but_does_not_lock_it(string stored)
    {
        Save();
        Damage("scba_trupps", "start_time", stored);

        var incident = IncidentRepository.Load(Path_);

        Assert.Contains(incident.ScbaTrupps, t => t.StartTime == UnreadableTime.Value);
        Assert.Empty(incident.DamagedAreas);
    }

    // A mistyped timer must not turn a running Einsatz read-only the next time it is opened.
    [Theory]
    [InlineData(99_999_999)]
    [InlineData(int.MaxValue)]
    public void An_Aufgabe_with_an_absurdly_long_timer_keeps_it_and_does_not_lock_the_Einsatz(int minutes)
    {
        var clock = new Clock();
        var incident = Incident.Start(clock, Op);
        incident.AddTask(clock, Op, "Nachfordern", null, TaskImportance.Low, TaskUrgency.Low, minutes);
        IncidentRepository.Save(Path_, incident);

        var loaded = IncidentRepository.Load(Path_);

        Assert.Empty(loaded.DamagedAreas);
        Assert.Equal(clock.Now.AddMinutes(minutes), Assert.Single(loaded.Tasks).DueAt);
    }

    // SQLite keeps a BLOB in a TEXT column as it is, so "not text" must not read as "not there".
    [Theory]
    [InlineData("closed_at")]
    [InlineData("lagefuehrung_node_id")]
    public void A_value_that_is_not_even_text_is_damage(string column)
    {
        Save();
        Tamper($"UPDATE incident_meta SET {column} = x'00ff';");

        Assert.Equal(["Einsatzdaten"], IncidentRepository.Load(Path_).DamagedAreas);
    }

    [Theory]
    [InlineData("1900-01-01T00:00:00+00:00")]
    [InlineData("2199-12-31T23:59:59+00:00")]
    public void The_first_and_the_last_plausible_date_read(string stored)
    {
        Save();
        Damage("scba_trupps", "start_time", stored);

        Assert.Contains(IncidentRepository.Load(Path_).ScbaTrupps, t => t.StartTime == DateTimeOffset.Parse(stored, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void An_Aufgabe_without_a_timer_is_not_damage()
    {
        var clock = new Clock();
        var incident = Incident.Start(clock, Op);
        incident.AddTask(clock, Op, "Nachfordern", null, TaskImportance.Low, TaskUrgency.Low, 0);
        IncidentRepository.Save(Path_, incident);

        var loaded = IncidentRepository.Load(Path_);

        Assert.Empty(loaded.DamagedAreas);
        Assert.Equal(DateTimeOffset.MaxValue, Assert.Single(loaded.Tasks).DueAt);
    }

    [Fact]
    public void Each_damaged_area_is_named_once()
    {
        Save();
        Tamper("UPDATE audit_events SET at = 'not-a-date'; UPDATE incident_meta SET started_at = 'not-a-date';");

        Assert.Equal(["Einsatzdaten", "Protokoll"], IncidentRepository.Load(Path_).DamagedAreas.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Opening_a_file_with_a_damaged_attachment_id_does_not_wipe_the_photo()
    {
        Save();
        var file = IncidentRepository.Load(Path_).Files[0];
        await new IncidentFileStore().SaveBytesAsync(Path_, IncidentFile.StorageFileName(file.Id, file.FileName), [1, 2, 3]);
        Tamper("UPDATE incident_files SET id = 'kein-guid' WHERE ordinal = 0;");

        IncidentRepository.Load(Path_);

        Assert.Equal(["010203"], Query("SELECT hex(bytes) FROM incident_file_blobs;"));
    }

    private static readonly SessionOperator Op = new("Muster", "FFB 12/1");

    // One row at least in every table, and a value in every date and id column.
    private void Save()
    {
        var clock = new Clock();
        var incident = Incident.Start(clock, Op, "Brand");
        incident.SeedChecklist([new ChecklistSeed(Guid.NewGuid(), "Aufbau", [("Blaulicht aus?", true)])]);

        var section = incident.AddCommandNode(clock, Op, CommandNodeKind.Abschnitt, "Nord");
        var sub = incident.AddCommandNode(clock, Op, CommandNodeKind.Unterabschnitt, "Nord 1", section.Id);
        var gone = incident.AddCommandNode(clock, Op, CommandNodeKind.Abschnitt, "Süd");
        incident.DissolveCommandNode(clock, Op, gone.Id);
        var lead = incident.AddCommandNode(clock, Op, CommandNodeKind.Partner, "Polizei");
        incident.SetLagefuehrung(clock, Op, lead.Id);

        var entry = incident.AddJournalEntry(clock, Op, EtbDirection.Incoming, "Meldung", from: "ILS", sectionId: section.Id);
        incident.EditJournalEntry(clock, Op, entry.Id, "Meldung, berichtigt", "ILS", null);
        incident.AssignRole(clock, Op, "Abschnittsleiter", "Beispiel", from: clock.Now, to: clock.Now.AddHours(1), nodeId: sub.Id);

        var unit = incident.AddForceUnit(clock, Op, "FFB", 9, callSign: "FFB 40/1");
        incident.UpdateForceStrength(clock, Op, unit.Id, 1, 9, 4);
        incident.MoveForceUnit(clock, Op, unit.Id, section.Id);

        var safety = incident.AddScbaTrupp(clock, "Sicherheitstrupp", TruppMember.Crew("A", "B"), 300);
        var trupp = incident.AddScbaTrupp(clock, "Angriffstrupp", TruppMember.Crew("C", "D"), 300);
        incident.SetScbaSafetyTrupp(trupp.Id, safety.Id);
        incident.StartScbaTrupp(clock, trupp.Id);
        incident.RecordScbaPressure(clock, trupp.Id, 250);
        incident.WithdrawScbaTrupp(clock, trupp.Id);
        incident.MarkScbaRemoved(clock, trupp.Id);

        incident.UpsertTimer("ils", clock.Now, 15, 30, true);
        incident.AddFile(clock, Op, "brand.jpg", "image/jpeg", 3);
        incident.AddTask(clock, Op, "Tür sichern", null, TaskImportance.High, TaskUrgency.High, 5, entry.Id);
        incident.SetTaskCompleted(incident.Tasks[0].Id, true, clock, Op);

        incident.AddCoBuilding(clock, Op, "Haus A", 1, 1);
        incident.RecordCoValues(clock, Op, incident.Buildings[0].Id, 0, 1, new Dictionary<Guid, decimal?> { [incident.Gases[0].Id] = 30m });
        var party = incident.AddInvolvedParty(clock, Op, "Erika Beispiel", null, null);
        incident.SetInvolvedPartyDwelling(party.Id, incident.Dwellings[0].Id);
        incident.SetInvolvedPartyWhereabouts(clock, party.Id, "Betreuung");

        var report = incident.AddSituationReport(clock, Op, "Muster", null, "Lage", null, null, null);
        incident.SendSituationReport(clock, Op, report.Id, "ILS");
        var item = incident.IssueItem(clock, Op, "Funkgerät", "Beispiel", null, null, null);
        incident.ReturnIssuedItem(clock, Op, item.Id);

        var here = new GeoPoint(48.1785, 11.2555);
        incident.AddMapSign(clock, Op, "vollbrand", "Vollbrand", here);
        incident.AddMapSketch(clock, Op, "rettungsweg", "Rettungsweg", false, [here, new(48.18, 11.26)]);
        incident.AddMapOverlay(
            clock, Op, Guid.NewGuid(), Guid.NewGuid(), "prognose.zip", "application/zip", 9, new MapOverlaySummary("Prognose", 2, clock.Now, clock.Now.AddHours(1)));
        incident.Close(clock, Op);
        IncidentRepository.Save(Path_, incident);
    }

    private static TheoryData<string, string, string> Data((string Table, string Column, string Area)[] columns)
    {
        var data = new TheoryData<string, string, string>();
        foreach (var (table, column, area) in columns)
        {
            data.Add(table, column, area);
        }

        return data;
    }

    // How many of everything there is, so that a dropped row shows wherever it was.
    private static int[] Rows(Incident i) =>
    [
        i.Journal.Count, i.Journal.Sum(e => e.Edits.Count), i.Roles.Count, i.Forces.Count, i.Forces.Sum(f => f.Edits.Count),
        i.ScbaTrupps.Count, i.ScbaTrupps.Sum(t => t.PressureReadings.Count), i.Audit.Count, i.Timers.Count, i.Files.Count,
        i.Tasks.Count, i.Tasks.Count(t => t.IsCompleted), i.Buildings.Count, i.Dwellings.Count, i.InvolvedParties.Count,
        i.SituationReports.Count, i.SituationReports.Count(r => r.SentAt is not null), i.IssuedItems.Count,
        i.IssuedItems.Count(x => x.ReturnedAt is not null), i.CommandNodes.Count, i.CommandNodes.Count(n => n.DissolvedAt is not null),
        i.MapOverlays.Count, i.MapSigns.Count, i.MapSketches.Count,
    ];

    // Damages the value in one row: the first that has one, or for a row with children the one they hang on.
    private void Damage(string table, string column, string value)
    {
        var row = (table, column) switch
        {
            ("etb_entries", "id") => "id IN (SELECT entry_id FROM etb_entry_edits)",
            ("co_dwellings", "id") => "id IN (SELECT dwelling_id FROM co_readings)",
            ("scba_trupps", "id") => "start_time IS NOT NULL",
            _ => $"rowid = (SELECT rowid FROM {table} WHERE {column} IS NOT NULL LIMIT 1)",
        };
        Assert.Equal(1, Tamper($"UPDATE {table} SET {column} = '{value}' WHERE {row};"));
    }

    [SuppressMessage("Security", "CA2100", Justification = "Test-only: the statement is built from this test's own constants to play a hostile file.")]
    private int Tamper(string sql)
    {
        using var cn = SqliteConnectionFactory.OpenExisting(Path_);
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteNonQuery();
    }

    [SuppressMessage("Security", "CA2100", Justification = "Test-only: the statement is one of this test's own constants.")]
    private List<string> Query(string sql)
    {
        using var cn = SqliteConnectionFactory.OpenReadOnly(Path_);
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset Now => new(2026, 12, 30, 14, 32, 0, TimeSpan.FromHours(1));
    }
}
