using LageBuch.Persistence.Sqlite;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence.Tests;

public class MigrationsTests : IDisposable
{
    private readonly string _path = Path.Join(Path.GetTempPath(), $"mig-{Guid.NewGuid():N}.lagebuch");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public void Fresh_database_starts_at_version_zero()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Assert.Equal(0, Migrations.GetVersion(cn));
    }

    [Fact]
    public void Migrate_brings_database_to_current_version_and_is_idempotent()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn));
        }

        // re-open and migrate again: no error, same version
        using (var cn2 = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn2);
            Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));
        }
    }

    [Fact]
    public void Migrate_creates_the_incident_tables()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn);
        using var cmd = cn.CreateCommand();
        cmd.CommandText =
            "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN " +
            "('incident_meta','checklist_items','etb_entries','role_assignments','force_units','audit_events');";
        Assert.Equal(6L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Migrate_creates_the_incident_files_table()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn);
        using var cmd = cn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='incident_files';";
        Assert.Equal(1L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Migrate_adds_the_display_name_column_to_incident_files()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn);
        using var cmd = cn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM pragma_table_info('incident_files') WHERE name='display_name';";
        Assert.Equal(1L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Migrate_adds_the_officer_count_column_and_the_force_unit_edits_table()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn);
        using var cmd = cn.CreateCommand();
        cmd.CommandText =
            "SELECT (SELECT count(*) FROM pragma_table_info('force_units') WHERE name='officer_count') + " +
            "       (SELECT count(*) FROM sqlite_master WHERE type='table' AND name='force_unit_edits');";
        Assert.Equal(2L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void V12_force_units_upgrade_to_v13_with_officer_count_defaulting_to_zero()
    {
        // A database stamped at 12 carries force_units without officer_count and rows whose
        // Gesamtstärke predates the GF split — after migrating they must read as 0/x/x.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (12);" +
                """
                CREATE TABLE force_units (
                    id TEXT PRIMARY KEY,
                    ordinal INTEGER NOT NULL,
                    brigade TEXT NOT NULL,
                    call_sign TEXT,
                    personnel_count INTEGER NOT NULL,
                    scba_count INTEGER NOT NULL DEFAULT 0,
                    status TEXT,
                    notes TEXT
                );
                INSERT INTO force_units (id, ordinal, brigade, call_sign, personnel_count, scba_count) VALUES ('u1', 0, 'Aich', NULL, 6, 2);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT officer_count FROM force_units WHERE id='u1';";
        Assert.Equal(0L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V1_database_upgrades_to_v2_and_gains_scba_tables()
    {
        // Build a database stamped at version 1, before the SCBA tables existed.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (1);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Assert.Equal(1, Migrations.GetVersion(cn));
            Migrations.Migrate(cn);
            Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn));

            using var check = cn.CreateCommand();
            check.CommandText =
                "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN " +
                "('scba_trupps','scba_pressure_readings');";
            Assert.Equal(2L, (long)check.ExecuteScalar()!);
        }
    }

    [Fact]
    public void V8_database_upgrades_to_v9_and_gains_the_checklist_mandatory_and_kind_columns()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (8);" +
                "CREATE TABLE checklist_items (id TEXT PRIMARY KEY, ordinal INTEGER NOT NULL, text TEXT NOT NULL, is_done INTEGER NOT NULL, note TEXT);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT count(*) FROM pragma_table_info('checklist_items') WHERE name IN ('is_mandatory','kind');";
        Assert.Equal(2L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V24_database_upgrades_to_v25_and_gains_the_involved_parties_table()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (24);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText =
            "SELECT count(*) FROM pragma_table_info('involved_parties') " +
            "WHERE name IN ('id','ordinal','name','phone','notes','created_by','created_at');";
        Assert.Equal(7L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V25_database_upgrades_to_v26_keeping_the_address_and_adding_blank_hausnummer_plz_and_ort()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (25);" +
                "CREATE TABLE incident_meta (id TEXT PRIMARY KEY, started_at TEXT NOT NULL, state INTEGER NOT NULL, incident_number TEXT, " +
                "ils_number TEXT, keyword TEXT, street TEXT, district TEXT, status TEXT, closed_at TEXT, closed_by TEXT);" +
                "INSERT INTO incident_meta (id, started_at, state, street, district) VALUES ('m', '2026-06-22T09:00:00+02:00', 0, 'Hauptstr. 12', 'Puch');";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT street, district, house_number, postal_code, place FROM incident_meta;";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal("Hauptstr. 12", r.GetString(0));
        Assert.Equal("Puch", r.GetString(1));
        Assert.True(r.IsDBNull(2));
        Assert.True(r.IsDBNull(3));
        Assert.True(r.IsDBNull(4));
    }

    [Fact]
    public void V26_database_upgrades_to_v27_with_every_beteiligte_in_no_wohnung()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (26);" +
                "CREATE TABLE involved_parties (id TEXT PRIMARY KEY, ordinal INTEGER NOT NULL, name TEXT NOT NULL, phone TEXT, " +
                "notes TEXT, created_by TEXT NOT NULL, created_at TEXT NOT NULL);" +
                "INSERT INTO involved_parties (id, ordinal, name, created_by, created_at) VALUES ('p', 0, 'Erika Beispiel', 'Muster', '2026-09-27T14:00:00+02:00');";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT name, dwelling_id, dwelling_label FROM involved_parties;";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal("Erika Beispiel", r.GetString(0));
        Assert.True(r.IsDBNull(1));
        Assert.True(r.IsDBNull(2));
    }

    [Fact]
    public void V27_database_upgrades_to_v28_with_no_beteiligte_aufenthaltsort_known()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (27);" +
                "CREATE TABLE involved_parties (id TEXT PRIMARY KEY, ordinal INTEGER NOT NULL, name TEXT NOT NULL, phone TEXT, " +
                "notes TEXT, created_by TEXT NOT NULL, created_at TEXT NOT NULL, dwelling_id TEXT, dwelling_label TEXT);" +
                "INSERT INTO involved_parties (id, ordinal, name, created_by, created_at) VALUES ('p', 0, 'Erika Beispiel', 'Muster', '2026-09-27T14:00:00+02:00');";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT name, whereabouts, whereabouts_at FROM involved_parties;";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal("Erika Beispiel", r.GetString(0));
        Assert.True(r.IsDBNull(1));
        Assert.True(r.IsDBNull(2));
    }

    [Fact]
    public void V28_database_upgrades_to_v29_and_its_tasks_gain_a_source_entry_column()
    {
        // A V28 file: today's schema minus the column, with a task already in it.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE incident_tasks DROP COLUMN source_entry_id;
                INSERT INTO incident_tasks (id, ordinal, text, assignee, importance, urgency, created_by, created_at, due_at)
                    VALUES ('7d1c4c1e-1f2a-4b3c-9d4e-5f6a7b8c9d0e', 0, 'Alt', '', 1, 1, 'Müller', '2026-08-24T09:00:00.0000000+02:00', '2026-08-24T09:15:00.0000000+02:00');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (28);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT source_entry_id FROM incident_tasks WHERE text = 'Alt';";
        Assert.Equal(DBNull.Value, check.ExecuteScalar()); // an old task reads back unlinked
    }

    [Fact]
    public void V29_database_upgrades_to_v30_and_gains_the_situation_reports_table()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (29);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText =
            "SELECT count(*) FROM pragma_table_info('situation_reports') " +
            "WHERE name IN ('id','ordinal','number','reporter','location','situation','measures','units','requests'," +
            "'created_by','created_at','sent_at','sent_by','etb_entry_id');";
        Assert.Equal(14L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V30_database_upgrades_to_v31_and_gains_the_attachment_blob_table()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (30);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText =
            "SELECT count(*) FROM pragma_table_info('incident_file_blobs') WHERE name IN ('storage_name','bytes');";
        Assert.Equal(2L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V31_database_upgrades_to_v32_and_its_druckabfragen_have_no_ort()
    {
        // A V31 file: today's schema minus the column, with a reading already in it.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE scba_pressure_readings DROP COLUMN location;
                INSERT INTO scba_pressure_readings (id, trupp_id, ordinal, reading_time, bar)
                    VALUES ('r', 't', 0, '2026-08-24T09:05:00.0000000+02:00', 240);
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (31);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT location FROM scba_pressure_readings WHERE id = 'r';";
        Assert.Equal(DBNull.Value, check.ExecuteScalar());
    }

    [Fact]
    public void V32_database_upgrades_to_v33_and_gains_the_issued_items_table()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (32);";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText =
            "SELECT count(*) FROM pragma_table_info('issued_items') " +
            "WHERE name IN ('id','ordinal','device','issued_to','issued_to_phone','issued_to_details','remark'," +
            "'issued_by','issued_at','returned_at','returned_by');";
        Assert.Equal(11L, (long)check.ExecuteScalar()!);
    }

    [Fact]
    public void V33_database_upgrades_to_v34_with_every_unit_and_funktion_unplaced()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        using (var cmd = cn.CreateCommand())
        {
            cmd.CommandText =
                "CREATE TABLE schema_version (version INTEGER NOT NULL); INSERT INTO schema_version (version) VALUES (33);" +
                "CREATE TABLE force_units (id TEXT PRIMARY KEY, ordinal INTEGER NOT NULL, brigade TEXT NOT NULL);" +
                "CREATE TABLE role_assignments (id TEXT PRIMARY KEY, ordinal INTEGER NOT NULL, role TEXT NOT NULL, person_name TEXT NOT NULL);" +
                "CREATE TABLE incident_meta (id TEXT PRIMARY KEY, started_at TEXT NOT NULL);" +
                "INSERT INTO force_units (id, ordinal, brigade) VALUES ('u', 0, 'FF Puch');" +
                "INSERT INTO role_assignments (id, ordinal, role, person_name) VALUES ('r', 0, 'EL', 'Muster');" +
                "INSERT INTO incident_meta (id, started_at) VALUES ('i', '2026-09-27T14:00:00+02:00');";
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText =
            "SELECT (SELECT node_id FROM force_units), (SELECT node_id FROM role_assignments), " +
            "(SELECT slot FROM role_assignments), (SELECT fuehrungsstufe FROM incident_meta), " +
            "(SELECT el_standort FROM incident_meta), (SELECT COUNT(*) FROM command_nodes);";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        for (var i = 0; i < 5; i++)
        {
            Assert.True(r.IsDBNull(i));
        }

        Assert.Equal(0, r.GetInt32(5));
    }

    [Fact]
    public void V34_database_upgrades_to_v35_and_its_wohnungen_have_no_schluesselnummer()
    {
        // A V34 file: today's schema minus the column, with a Wohnung already in it.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE co_dwellings DROP COLUMN key_number;
                INSERT INTO co_dwellings (id, building_id, floor_ordinal, apartment_number, status, key_available)
                    VALUES ('d', 'b', 0, 1, 0, 1);
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (34);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT key_number FROM co_dwellings WHERE id = 'd';";
        Assert.Equal(DBNull.Value, check.ExecuteScalar());
    }

    [Fact]
    public void V35_database_upgrades_to_v36_and_nothing_in_it_is_on_the_lagekarte()
    {
        // A V35 file: today's schema minus the Lagekarte columns, with an Einsatz and a unit in it.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE incident_meta DROP COLUMN location_lat;
                ALTER TABLE incident_meta DROP COLUMN location_lon;
                ALTER TABLE force_units DROP COLUMN position_lat;
                ALTER TABLE force_units DROP COLUMN position_lon;
                INSERT INTO incident_meta (id, started_at, state) VALUES ('i', '2026-10-27T14:00:00+01:00', 0);
                INSERT INTO force_units (id, ordinal, brigade, personnel_count) VALUES ('u', 0, 'Aich', 6);
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (35);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT location_lat, location_lon FROM incident_meta WHERE id = 'i';";
        using (var r = check.ExecuteReader())
        {
            Assert.True(r.Read());
            Assert.True(r.IsDBNull(0) && r.IsDBNull(1));
        }

        check.CommandText = "SELECT position_lat, position_lon FROM force_units WHERE id = 'u';";
        using (var r = check.ExecuteReader())
        {
            Assert.True(r.Read());
            Assert.True(r.IsDBNull(0) && r.IsDBNull(1));
        }
    }

    [Fact]
    public void V38_database_upgrades_to_v39_and_its_units_carry_no_sign_details()
    {
        // A V38 file: today's schema minus the taktische-Zeichen columns, with a unit on the map.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE force_units DROP COLUMN vehicle_type;
                ALTER TABLE force_units DROP COLUMN label_dx;
                ALTER TABLE force_units DROP COLUMN label_dy;
                INSERT INTO force_units (id, ordinal, brigade, personnel_count, position_lat, position_lon) VALUES ('u', 0, 'Aich', 6, 48.1785, 11.2555);
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (38);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT vehicle_type, label_dx, label_dy, position_lat FROM force_units WHERE id = 'u';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0) && r.IsDBNull(1) && r.IsDBNull(2));
        Assert.Equal(48.1785, r.GetDouble(3), precision: 6);
    }

    [Fact]
    public void V39_database_upgrades_to_v40_and_no_fuehrungsstelle_has_a_fuehrungsfahrzeug()
    {
        // A V39 file: today's schema minus the Führungsfahrzeug columns, with an Abschnitt.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE incident_meta DROP COLUMN el_fuehrungsfahrzeug;
                ALTER TABLE command_nodes DROP COLUMN fuehrungsfahrzeug;
                INSERT INTO incident_meta (id, started_at, state, el_rufname) VALUES ('i', '2026-11-01T10:00:00Z', 0, 'Florian EL');
                INSERT INTO command_nodes (id, ordinal, kind, name, standort) VALUES ('n', 0, 'abschnitt', 'Nord', 'Hof');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (39);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = """
            SELECT m.el_fuehrungsfahrzeug, m.el_rufname, n.fuehrungsfahrzeug, n.standort
            FROM incident_meta m, command_nodes n WHERE m.id = 'i' AND n.id = 'n';
            """;
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0) && r.IsDBNull(2));
        Assert.Equal(("Florian EL", "Hof"), (r.GetString(1), r.GetString(3)));
    }

    [Fact]
    public void V44_database_upgrades_to_v45_and_its_gases_have_no_upper_alarm()
    {
        // A V44 file: today's schema minus co_gases.upper_alarm, with a falling O2.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE co_gases DROP COLUMN upper_alarm;
                INSERT INTO co_gases (id, ordinal, name, unit, direction, elevated, dangerous, lethal, plausible_up_to)
                    VALUES ('g', 0, 'O2', 'Vol-%', 1, '19', '17', '10', '25');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (44);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT upper_alarm, elevated, plausible_up_to FROM co_gases WHERE id = 'g';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0));
        Assert.Equal(("19", "25"), (r.GetString(1), r.GetString(2)));
    }

    [Fact]
    public void V46_database_upgrades_to_v47_and_its_etb_entries_have_no_abschnitt()
    {
        // A V46 file: today's schema minus etb_entries.section_id/section_name, with one entry.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE etb_entries DROP COLUMN section_id;
                ALTER TABLE etb_entries DROP COLUMN section_name;
                INSERT INTO etb_entries (id, ordinal, timestamp, direction, from_party, to_party, text, entered_by)
                    VALUES ('e', 0, '2026-06-22T09:00:00+02:00', 2, NULL, NULL, 'Lage', 'Muster');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (46);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT section_id, section_name, text FROM etb_entries WHERE id = 'e';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0) && r.IsDBNull(1));
        Assert.Equal("Lage", r.GetString(2));
    }

    [Fact]
    public void V47_database_upgrades_to_v48_and_its_Bereitstellungsraeume_are_off_the_map()
    {
        // A V47 file: today's schema minus the command nodes' place on the Lagekarte (#966).
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE command_nodes DROP COLUMN position_lat;
                ALTER TABLE command_nodes DROP COLUMN position_lon;
                ALTER TABLE command_nodes DROP COLUMN label_dx;
                ALTER TABLE command_nodes DROP COLUMN label_dy;
                INSERT INTO command_nodes (id, ordinal, kind, name, standort) VALUES ('n', 0, 'bereitstellung', 'BR Nord', 'Parkplatz');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (47);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT position_lat, position_lon, label_dx, label_dy, standort FROM command_nodes WHERE id = 'n';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0) && r.IsDBNull(1) && r.IsDBNull(2) && r.IsDBNull(3));
        Assert.Equal("Parkplatz", r.GetString(4));
    }

    [Fact]
    public void V51_database_upgrades_to_v52_and_has_no_lines_or_areas_yet()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                DROP TABLE map_sketches;
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (51);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT count(*) FROM map_sketches;";
        Assert.Equal(0L, check.ExecuteScalar());
    }

    [Fact]
    public void V49_database_upgrades_to_v50_and_has_no_taktische_Zeichen_yet()
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                DROP TABLE map_signs;
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (49);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT count(*) FROM map_signs;";
        Assert.Equal(0L, check.ExecuteScalar());
    }

    [Fact]
    public void V48_database_upgrades_to_v49_and_its_etb_edits_carry_the_entrys_von_and_an()
    {
        // A V48 file: today's schema minus etb_entry_edits.previous_from/previous_to, with one
        // edited entry. Von and An could not be edited before V49, so the edit's prior version
        // carried the entry's own Von and An.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE etb_entry_edits DROP COLUMN previous_from;
                ALTER TABLE etb_entry_edits DROP COLUMN previous_to;
                INSERT INTO etb_entries (id, ordinal, timestamp, direction, from_party, to_party, text, entered_by)
                    VALUES ('e', 0, '2026-06-22T09:00:00+02:00', 1, 'Florian 1/44', NULL, 'Lage korrigiert', 'Muster');
                INSERT INTO etb_entry_edits (id, entry_id, ordinal, previous_text, edited_by, edited_at)
                    VALUES ('x', 'e', 0, 'Lage', 'Muster', '2026-06-22T09:05:00+02:00');
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (48);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = "SELECT previous_from, previous_to FROM etb_entry_edits WHERE id = 'x';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.Equal("Florian 1/44", r.GetString(0));
        Assert.True(r.IsDBNull(1));
    }

    [Fact]
    public void A_file_stamped_49_without_the_etb_edit_columns_gets_them_backfilled_not_left_empty()
    {
        // A parallel branch's build stamped 49 but never added previous_from/previous_to. Left to
        // SchemaGuard they would be NULL, and the Verlauf would claim the edit emptied Von.
        SeedEditedEntryWithoutPriorParties(stampedVersion: 49, keepPreviousFrom: false);

        var (from, to) = ReadPriorParties();
        Assert.Equal("Florian 1/44", from);
        Assert.Equal("ELW 1", to);
    }

    [Fact]
    public void A_file_missing_only_previous_to_keeps_its_previous_from_and_backfills_previous_to()
    {
        SeedEditedEntryWithoutPriorParties(stampedVersion: 48, keepPreviousFrom: true);

        var (from, to) = ReadPriorParties();
        Assert.Equal("Florian 1/43", from);
        Assert.Equal("ELW 1", to);
    }

    [Fact]
    public void A_file_whose_etb_entries_lack_von_and_an_still_opens_and_is_repaired()
    {
        // A foreign build left etb_entries without from_party/to_party. SchemaGuard repairs them,
        // so the V48 backfill must not read them first and fail the open.
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO etb_entries (id, ordinal, timestamp, direction, from_party, to_party, text, entered_by)
                    VALUES ('e', 0, '2026-06-22T09:00:00+02:00', 1, 'Florian 1/44', 'ELW 1', 'Lage korrigiert', 'Muster');
                INSERT INTO etb_entry_edits (id, entry_id, ordinal, previous_text, edited_by, edited_at)
                    VALUES ('x', 'e', 0, 'Lage', 'Muster', '2026-06-22T09:05:00+02:00');
                ALTER TABLE etb_entry_edits DROP COLUMN previous_from;
                ALTER TABLE etb_entry_edits DROP COLUMN previous_to;
                ALTER TABLE etb_entries DROP COLUMN from_party;
                ALTER TABLE etb_entries DROP COLUMN to_party;
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES (47);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        using var cn2 = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn2);
        Assert.Equal(Migrations.CurrentVersion, Migrations.GetVersion(cn2));

        using var check = cn2.CreateCommand();
        check.CommandText = """
            SELECT d.previous_from, d.previous_to, e.from_party, e.to_party
            FROM etb_entry_edits d JOIN etb_entries e ON e.id = d.entry_id WHERE d.id = 'x';
            """;
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        Assert.True(r.IsDBNull(0) && r.IsDBNull(1) && r.IsDBNull(2) && r.IsDBNull(3));
    }

    // Drops previous_to, and previous_from too unless keepPreviousFrom, which instead gives it a
    // value of its own the migration must not overwrite.
    private void SeedEditedEntryWithoutPriorParties(int stampedVersion, bool keepPreviousFrom)
    {
        using (var cn = SqliteConnectionFactory.OpenReadWrite(_path))
        {
            Migrations.Migrate(cn);
            using var seed = cn.CreateCommand();
            seed.CommandText = """
                INSERT INTO etb_entries (id, ordinal, timestamp, direction, from_party, to_party, text, entered_by)
                    VALUES ('e', 0, '2026-06-22T09:00:00+02:00', 1, 'Florian 1/44', 'ELW 1', 'Lage korrigiert', 'Muster');
                INSERT INTO etb_entry_edits (id, entry_id, ordinal, previous_text, edited_by, edited_at, previous_from)
                    VALUES ('x', 'e', 0, 'Lage', 'Muster', '2026-06-22T09:05:00+02:00', 'Florian 1/43');
                ALTER TABLE etb_entry_edits DROP COLUMN previous_to;
                DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES ($v);
                """;
            seed.Parameters.AddWithValue("$v", stampedVersion);
            seed.ExecuteNonQuery();
            if (!keepPreviousFrom)
            {
                using var drop = cn.CreateCommand();
                drop.CommandText = "ALTER TABLE etb_entry_edits DROP COLUMN previous_from;";
                drop.ExecuteNonQuery();
            }
        }

        SqliteConnection.ClearAllPools();
    }

    private (string? From, string? To) ReadPriorParties()
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(_path);
        Migrations.Migrate(cn);
        using var check = cn.CreateCommand();
        check.CommandText = "SELECT previous_from, previous_to FROM etb_entry_edits WHERE id = 'x';";
        using var r = check.ExecuteReader();
        Assert.True(r.Read());
        return (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1));
    }
}
