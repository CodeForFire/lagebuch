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

// #1106: a damaged date or id costs no more than itself, and never goes unmentioned.
public sealed class DamagedIncidentLoadTests : IDisposable
{
    // table, column, what the Lagebuchführer reads about one damaged value in it.
    private static readonly (string Table, string Column, string Says)[] Dates =
    [
        ("incident_meta", "started_at", "Einsatzdaten: 1 Zeit unlesbar"),
        ("incident_meta", "closed_at", "Einsatzdaten: 1 Zeit unlesbar"),
        ("etb_entries", "timestamp", "ETB: 1 Zeit unlesbar"),
        ("etb_entry_edits", "edited_at", "ETB: 1 Zeit unlesbar"),
        ("role_assignments", "from_time", "Funktionen: 1 Zeit unlesbar"),
        ("role_assignments", "to_time", "Funktionen: 1 Zeit unlesbar"),
        ("force_unit_edits", "edited_at", "Kräfte: 1 Zeit unlesbar"),
        ("scba_trupps", "registered_at", "Atemschutz: 1 Zeit unlesbar"),
        ("scba_trupps", "start_time", "Atemschutz: 1 Zeit unlesbar"),
        ("scba_trupps", "withdraw_time", "Atemschutz: 1 Zeit unlesbar"),
        ("scba_trupps", "exit_time", "Atemschutz: 1 Zeit unlesbar"),
        ("scba_pressure_readings", "reading_time", "Atemschutz: 1 Zeit unlesbar"),
        ("audit_events", "at", "Protokoll: 1 Zeit unlesbar"),
        ("incident_timers", "cycle_anchor", "Erinnerungen: 1 Zeit unlesbar"),
        ("incident_files", "added_at", "Dateien: 1 Zeit unlesbar"),
        ("incident_tasks", "created_at", "Aufgaben: 1 Zeit unlesbar"),
        ("incident_tasks", "due_at", "Aufgaben: 1 Zeit unlesbar"),
        ("incident_tasks", "completed_at", "Aufgaben: 1 Zeit unlesbar"),
        ("co_readings", "measured_at", "Gasmessung: 1 Zeit unlesbar"),
        ("involved_parties", "created_at", "Beteiligte: 1 Zeit unlesbar"),
        ("involved_parties", "whereabouts_at", "Beteiligte: 1 Zeit unlesbar"),
        ("situation_reports", "created_at", "Lagemeldungen: 1 Zeit unlesbar"),
        ("situation_reports", "sent_at", "Lagemeldungen: 1 Zeit unlesbar"),
        ("issued_items", "issued_at", "Ausgabe: 1 Zeit unlesbar"),
        ("issued_items", "returned_at", "Ausgabe: 1 Zeit unlesbar"),
        ("command_nodes", "dissolved_at", "Führung: 1 Zeit unlesbar"),
        ("map_overlays", "imported_at", "Lagekarte: 1 Zeit unlesbar"),
        ("map_overlays", "first_time", "Lagekarte: 1 Zeit unlesbar"),
        ("map_overlays", "last_time", "Lagekarte: 1 Zeit unlesbar"),
        ("map_signs", "placed_at", "Lagekarte: 1 Zeit unlesbar"),
        ("map_sketches", "drawn_at", "Lagekarte: 1 Zeit unlesbar"),
    ];

    private static readonly (string Table, string Column, string Says)[] Ids =
    [
        ("incident_meta", "id", "Einsatzdaten: 1 Kennung unlesbar"),
        ("incident_meta", "lagefuehrung_node_id", "Einsatzdaten: 1 Kennung unlesbar"),
        ("checklist_lists", "id", "Checkliste: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("checklist_items", "id", "Checkliste: 1 Kennung unlesbar"),
        ("checklist_items", "list_id", "Checkliste: 1 Eintrag nicht zuzuordnen"),
        ("etb_entries", "id", "ETB: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("etb_entries", "section_id", "ETB: 1 Kennung unlesbar"),
        ("etb_entry_edits", "entry_id", "ETB: 1 Eintrag nicht zuzuordnen"),
        ("role_assignments", "id", "Funktionen: 1 Kennung unlesbar"),
        ("role_assignments", "node_id", "Funktionen: 1 Kennung unlesbar"),
        ("force_units", "id", "Kräfte: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("force_units", "node_id", "Kräfte: 1 Kennung unlesbar"),
        ("force_unit_edits", "unit_id", "Kräfte: 1 Eintrag nicht zuzuordnen"),
        ("scba_trupps", "id", "Atemschutz: 1 Kennung unlesbar, 3 Einträge nicht zuzuordnen"),
        ("scba_trupps", "safety_trupp_id", "Atemschutz: 1 Kennung unlesbar"),
        ("scba_trupp_members", "trupp_id", "Atemschutz: 1 Eintrag nicht zuzuordnen"),
        ("scba_pressure_readings", "trupp_id", "Atemschutz: 1 Eintrag nicht zuzuordnen"),
        ("incident_files", "id", "Dateien: 1 Dateiinhalt nicht zuzuordnen"),
        ("incident_tasks", "id", "Aufgaben: 1 Kennung unlesbar"),
        ("incident_tasks", "source_entry_id", "Aufgaben: 1 Kennung unlesbar"),
        ("co_buildings", "id", "Gasmessung: 1 Kennung unlesbar, 2 Einträge nicht zuzuordnen"),
        ("co_gases", "id", "Gasmessung: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("co_dwellings", "id", "Gasmessung: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("co_dwellings", "building_id", "Gasmessung: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"),
        ("co_readings", "dwelling_id", "Gasmessung: 1 Eintrag nicht zuzuordnen"),
        ("co_readings", "gas_id", "Gasmessung: 1 Kennung unlesbar"),
        ("involved_parties", "id", "Beteiligte: 1 Kennung unlesbar"),
        ("involved_parties", "dwelling_id", "Beteiligte: 1 Kennung unlesbar"),
        ("situation_reports", "id", "Lagemeldungen: 1 Kennung unlesbar"),
        ("situation_reports", "etb_entry_id", "Lagemeldungen: 1 Kennung unlesbar"),
        ("issued_items", "id", "Ausgabe: 1 Kennung unlesbar"),
        ("command_nodes", "id", "Führung: 1 Kennung unlesbar"),
        ("command_nodes", "parent_id", "Führung: 1 Kennung unlesbar"),
        ("map_overlays", "id", "Lagekarte: 1 Kennung unlesbar"),
        ("map_overlays", "file_id", "Lagekarte: 1 Eintrag nicht zuzuordnen"),
        ("map_signs", "id", "Lagekarte: 1 Kennung unlesbar"),
        ("map_sketches", "id", "Lagekarte: 1 Kennung unlesbar"),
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
    public void An_unreadable_date_costs_no_row_and_is_reported(string table, string column, string says)
    {
        Save();
        var before = Rows(IncidentRepository.Load(Path_));
        Damage(table, column, "not-a-date");

        var loaded = IncidentRepository.LoadWithDamage(Path_);

        Assert.Equal([says], loaded.Damage.Lines);
        Assert.True(loaded.Damage.LosesOriginal);
        Assert.Equal(before, Rows(loaded.Incident));
    }

    [Theory]
    [MemberData(nameof(DamagedIds))]
    public void An_unreadable_id_never_keeps_the_Einsatz_from_opening_and_is_reported(string table, string column, string says)
    {
        Save();
        Damage(table, column, "kein-guid");

        var loaded = IncidentRepository.LoadWithDamage(Path_);

        Assert.Equal([says], loaded.Damage.Lines);
        Assert.True(loaded.Damage.LosesOriginal);

        // What was loaded can be written and read again, now without damaged ids. Only a Wohnung
        // whose Haus is lost stays in the file, so it is still reported, but nothing more is lost.
        IncidentRepository.Save(Path_, loaded.Incident);
        var again = IncidentRepository.LoadWithDamage(Path_).Damage;
        Assert.False(again.LosesOriginal);
        Assert.Equal((table, column) is ("co_buildings", "id") or ("co_dwellings", "building_id"), !again.IsNone);
    }

    // SQLite keeps a BLOB in a TEXT column as it is, so "not text" must not read as "not there".
    [Theory]
    [InlineData("closed_at", "Einsatzdaten: 1 Zeit unlesbar")]
    [InlineData("lagefuehrung_node_id", "Einsatzdaten: 1 Kennung unlesbar")]
    public void A_value_that_is_not_even_text_is_reported(string column, string says)
    {
        Save();
        Tamper($"UPDATE incident_meta SET {column} = x'00ff';");

        var damage = IncidentRepository.LoadWithDamage(Path_).Damage;

        Assert.Equal([says], damage.Lines);
        Assert.True(damage.LosesOriginal);
    }

    [Fact]
    public void A_current_value_whose_gas_id_is_unreadable_is_reported()
    {
        Save();
        Tamper("""UPDATE co_dwellings SET gas_values = '{"kein-guid":"30"}' WHERE id IN (SELECT dwelling_id FROM co_readings);""");

        var damage = IncidentRepository.LoadWithDamage(Path_).Damage;

        Assert.Equal(["Gasmessung: 1 Kennung unlesbar"], damage.Lines);
        Assert.True(damage.LosesOriginal);
    }

    [Fact]
    public void A_current_value_without_a_reading_is_counted_when_its_gas_is_lost()
    {
        Save();
        Tamper("DELETE FROM co_readings; UPDATE co_gases SET id = 'kein-guid';");

        Assert.Equal(
            ["Gasmessung: 1 Kennung unlesbar, 1 Eintrag nicht zuzuordnen"],
            IncidentRepository.LoadWithDamage(Path_).Damage.Lines);
    }

    [Fact]
    public void A_reading_without_any_gas_is_reported()
    {
        Save();
        Tamper("UPDATE co_readings SET gas_id = NULL;");

        Assert.Equal(["Gasmessung: 1 Eintrag nicht zuzuordnen"], IncidentRepository.LoadWithDamage(Path_).Damage.Lines);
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
    public void A_healthy_file_reports_nothing()
    {
        Save();

        Assert.Same(LoadDamage.None, IncidentRepository.LoadWithDamage(Path_).Damage);
    }

    [Fact]
    public void An_entry_with_an_unreadable_time_keeps_its_text_and_says_so_after_every_save()
    {
        Save();
        Damage("etb_entries", "timestamp", "not-a-date");

        var first = IncidentRepository.LoadWithDamage(Path_);
        IncidentRepository.Save(Path_, first.Incident);
        var second = IncidentRepository.LoadWithDamage(Path_);

        var entry = Assert.Single(second.Incident.Journal, e => UnreadableTime.IsUnreadable(e.Timestamp));
        Assert.False(string.IsNullOrEmpty(entry.Text));
        Assert.Equal(["ETB: 1 Zeit unlesbar"], second.Damage.Lines);
        Assert.False(second.Damage.LosesOriginal);
    }

    [Fact]
    public void An_unreadable_exit_time_still_means_the_Trupp_is_out()
    {
        Save();
        Damage("scba_trupps", "exit_time", "not-a-date");

        Assert.Contains(IncidentRepository.Load(Path_).ScbaTrupps, t => t.IsReturned && t.ExitTime == UnreadableTime.Value);
    }

    [Fact]
    public void An_unreadable_start_time_of_a_Trupp_under_air_raises_the_alarm()
    {
        Save();
        Tamper("UPDATE scba_trupps SET start_time = 'not-a-date', withdraw_time = NULL, exit_time = NULL WHERE start_time IS NOT NULL;");

        var trupp = Assert.Single(IncidentRepository.Load(Path_).ScbaTrupps, t => t.HasStarted);

        Assert.True(trupp.IsTimeAlarm(new Clock().Now));
    }

    [Theory]
    [InlineData("9999-12-31T23:00:00+00:00")]
    [InlineData("2200-01-01T00:00:00+00:00")]
    [InlineData("1899-12-31T23:59:59+00:00")]
    [InlineData("")]
    public void A_date_no_Einsatz_can_have_is_unreadable(string stored)
    {
        Save();
        Damage("scba_trupps", "start_time", stored);

        Assert.Equal(["Atemschutz: 1 Zeit unlesbar"], IncidentRepository.LoadWithDamage(Path_).Damage.Lines);
    }

    [Theory]
    [InlineData("1900-01-01T00:00:00+00:00")]
    [InlineData("2199-12-31T23:59:59+00:00")]
    public void The_first_and_the_last_plausible_date_read(string stored)
    {
        Save();
        Damage("scba_trupps", "start_time", stored);

        Assert.True(IncidentRepository.LoadWithDamage(Path_).Damage.IsNone);
    }

    [Fact]
    public void An_Aufgabe_without_a_timer_is_not_damage()
    {
        var clock = new Clock();
        var incident = Incident.Start(clock, Op);
        incident.AddTask(clock, Op, "Nachfordern", null, TaskImportance.Low, TaskUrgency.Low, 0);
        IncidentRepository.Save(Path_, incident);

        var loaded = IncidentRepository.LoadWithDamage(Path_);

        Assert.True(loaded.Damage.IsNone);
        Assert.Equal(DateTimeOffset.MaxValue, Assert.Single(loaded.Incident.Tasks).DueAt);
    }

    [Fact]
    public void Rows_damaged_alike_stay_together()
    {
        Save();
        var before = IncidentRepository.Load(Path_).Checklists[0].Items.Count;
        Tamper("UPDATE checklist_lists SET id = 'kein-guid'; UPDATE checklist_items SET list_id = 'kein-guid';");

        var loaded = IncidentRepository.LoadWithDamage(Path_);

        Assert.Equal(before, loaded.Incident.Checklists[0].Items.Count);
        Assert.Equal(["Checkliste: 1 Kennung unlesbar"], loaded.Damage.Lines);
    }

    [Fact]
    public void Several_areas_are_each_named_with_their_counts()
    {
        Save();
        Tamper("UPDATE audit_events SET at = 'not-a-date'; UPDATE incident_meta SET started_at = 'not-a-date';");
        var events = Query("SELECT at FROM audit_events;").Count;

        Assert.True(events > 1);
        Assert.Equal(
            ["Einsatzdaten: 1 Zeit unlesbar", $"Protokoll: {events} Zeiten unlesbar"],
            IncidentRepository.LoadWithDamage(Path_).Damage.Lines);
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

    [Fact]
    public void The_copy_of_a_damaged_file_holds_what_could_not_be_read()
    {
        Save();
        Damage("etb_entries", "timestamp", "not-a-date");
        IncidentRepository.Load(Path_);

        var copy = IncidentRepository.KeepDamagedCopy(Path_);

        Assert.Equal(Path.Join(_dir, "einsatz (beschädigt).lagebuch"), copy);
        Assert.Contains("not-a-date", Query("SELECT timestamp FROM etb_entries;", copy));
        Assert.Equal(["ETB: 1 Zeit unlesbar"], IncidentRepository.LoadWithDamage(copy).Damage.Lines);
    }

    [Fact]
    public void The_copy_includes_what_is_still_in_the_wal()
    {
        Save();
        using var open = SqliteConnectionFactory.OpenExisting(Path_);
        using (var cmd = open.CreateCommand())
        {
            cmd.CommandText = "UPDATE incident_meta SET started_at = 'nur im wal';";
            cmd.ExecuteNonQuery();
        }

        Assert.True(new FileInfo(Path_ + "-wal").Length > 0);

        Assert.Equal(["nur im wal"], Query("SELECT started_at FROM incident_meta;", IncidentRepository.KeepDamagedCopy(Path_)));
    }

    [Fact]
    public void A_copy_never_overwrites_an_earlier_one()
    {
        Save();
        var first = IncidentRepository.KeepDamagedCopy(Path_);
        var bytes = File.ReadAllBytes(first);

        var second = IncidentRepository.KeepDamagedCopy(Path_);

        Assert.Equal(Path.Join(_dir, "einsatz (beschädigt 2).lagebuch"), second);
        Assert.Equal(bytes, File.ReadAllBytes(first));
    }

    [Fact]
    public void A_copy_that_fails_leaves_no_file_behind()
    {
        File.WriteAllText(Path_, "nicht wirklich eine Einsatzdatei, aber lang genug, um geöffnet zu werden");

        Assert.ThrowsAny<SqliteException>(() => IncidentRepository.KeepDamagedCopy(Path_));

        Assert.Equal([Path_], Directory.GetFiles(_dir));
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

    private static TheoryData<string, string, string> Data((string Table, string Column, string Says)[] columns)
    {
        var data = new TheoryData<string, string, string>();
        foreach (var (table, column, says) in columns)
        {
            data.Add(table, column, says);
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
    private List<string> Query(string sql, string? path = null)
    {
        using var cn = SqliteConnectionFactory.OpenReadOnly(path ?? Path_);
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
