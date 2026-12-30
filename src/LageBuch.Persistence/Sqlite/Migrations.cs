using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using LageBuch.Domain;
using LageBuch.Domain.Atemschutz;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence.Sqlite;

public static class Migrations
{
    public const int CurrentVersion = 52;

    public static int GetVersion(SqliteConnection cn)
    {
        ArgumentNullException.ThrowIfNull(cn);
        using (var create = cn.CreateCommand())
        {
            create.CommandText = "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);";
            create.ExecuteNonQuery();
        }

        using var read = cn.CreateCommand();
        read.CommandText = "SELECT version FROM schema_version LIMIT 1;";
        var result = read.ExecuteScalar();
        return result is null ? 0 : Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    public static void Migrate(SqliteConnection cn)
    {
        ArgumentNullException.ThrowIfNull(cn);
        var version = GetVersion(cn);

        // Refuse a file from the future rather than treating "no migration applies" as "already
        // current". Without this, SetVersion below stamps CurrentVersion over the higher marker,
        // so the file silently claims a schema it does not have -- and the next read fails deep in
        // a SELECT against a column the newer build had already dropped.
        if (version > CurrentVersion)
        {
            throw new UnsupportedSchemaVersionException(version, CurrentVersion);
        }

        using var tx = cn.BeginTransaction();
        if (version < 1)
        {
            ApplyV1(cn, tx);
        }

        if (version < 2)
        {
            ApplyV2(cn, tx);
        }

        if (version < 3)
        {
            ApplyV3(cn, tx);
        }

        if (version < 4)
        {
            ApplyV4(cn, tx);
        }

        if (version < 5)
        {
            ApplyV5(cn, tx);
        }

        if (version < 6)
        {
            ApplyV6(cn, tx);
        }

        if (version < 7)
        {
            ApplyV7(cn, tx);
        }

        if (version < 8)
        {
            ApplyV8(cn, tx);
        }

        if (version < 9)
        {
            ApplyV9(cn, tx);
        }

        if (version < 10)
        {
            ApplyV10(cn, tx);
        }

        if (version < 11)
        {
            ApplyV11(cn, tx);
        }

        if (version < 12)
        {
            ApplyV12(cn, tx);
        }

        if (version < 13)
        {
            ApplyV13(cn, tx);
        }

        if (version < 14)
        {
            ApplyV14(cn, tx);
        }

        if (version < 15)
        {
            ApplyV15(cn, tx);
        }

        if (version < 16)
        {
            ApplyV16(cn, tx);
        }

        if (version < 17)
        {
            ApplyV17(cn, tx);
        }

        if (version < 18)
        {
            ApplyV18(cn, tx);
        }

        if (version < 19)
        {
            ApplyV19(cn, tx);
        }

        if (version < 20)
        {
            ApplyV20(cn, tx);
        }

        if (version < 21)
        {
            ApplyV21(cn, tx);
        }

        if (version < 22)
        {
            ApplyV22(cn, tx);
        }

        if (version < 23)
        {
            ApplyV23(cn, tx);
        }

        if (version < 24)
        {
            ApplyV24(cn, tx);
        }

        if (version < 25)
        {
            ApplyV25(cn, tx);
        }

        // Stryker disable all : V26 only adds nullable columns that SchemaGuard.Reconcile below adds
        // identically on every open, so skipping it is unobservable; the step stays for the version
        // history and as the place a later backfill would go.
        if (version < 26)
        {
            ApplyV26(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V27 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 27)
        {
            ApplyV27(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V28 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 28)
        {
            ApplyV28(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V29 only adds a nullable column that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 29)
        {
            ApplyV29(cn, tx);

            // Stryker restore all
        }

        if (version < 30)
        {
            ApplyV30(cn, tx);
        }

        if (version < 31)
        {
            ApplyV31(cn, tx);
        }

        // Stryker disable all : V32 only adds a nullable column that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 32)
        {
            ApplyV32(cn, tx);

            // Stryker restore all
        }

        if (version < 33)
        {
            ApplyV33(cn, tx);
        }

        // Stryker disable all : V34 only adds a table and nullable columns that SchemaGuard.Reconcile
        // below adds identically on every open; see V26.
        if (version < 34)
        {
            ApplyV34(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V35 only adds a nullable column that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 35)
        {
            ApplyV35(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V36 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 36)
        {
            ApplyV36(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V37 only adds a nullable column that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 37)
        {
            ApplyV37(cn, tx);

            // Stryker restore all
        }

        if (version < 38)
        {
            ApplyV38(cn, tx);
        }

        // Stryker disable all : V39 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 39)
        {
            ApplyV39(cn, tx);

            // Stryker restore all
        }

        // Stryker disable all : V40 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 40)
        {
            ApplyV40(cn, tx);

            // Stryker restore all
        }

        if (version < 41)
        {
            ApplyV41(cn, tx);
        }

        if (version < 42)
        {
            ApplyV42(cn, tx);
        }

        if (version < 43)
        {
            ApplyV43(cn, tx);
        }

        if (version < 44)
        {
            ApplyV44(cn, tx);
        }

        if (version < 45)
        {
            ApplyV45(cn, tx);
        }

        if (version < 46)
        {
            ApplyV46(cn, tx);
        }

        if (version < 47)
        {
            ApplyV47(cn, tx);
        }

        // Stryker disable all : V48 only adds nullable columns that SchemaGuard.Reconcile below
        // adds identically on every open; see V26.
        if (version < 48)
        {
            ApplyV48(cn, tx);

            // Stryker restore all
        }

        // Not behind `version < 49`: a parallel branch's build can stamp 49 on a file whose edits
        // lack these columns, and SchemaGuard would add them as NULL -- which reads as "Von and An
        // were empty" and puts a correction nobody made into the Verlauf and the Bericht. The step
        // guards itself, so on a file that already has both columns it does nothing.
        ApplyV49(cn, tx);

        if (version < 50)
        {
            ApplyV50(cn, tx);
        }

        if (version < 51)
        {
            // Stryker disable once all : SchemaGuard.Reconcile adds this same column on every open (see V26).
            ApplyV51(cn, tx);
        }

        if (version < 52)
        {
            ApplyV52(cn, tx);
        }

        // The version gate above is not proof that the steps it skipped ever ran: a build from a
        // parallel branch numbers its own migrations too, so a file can carry a marker this lineage
        // never put there and be missing a column no `version < N` will ever add back. Reconcile the
        // file's real shape against the expected schema on every open -- after the versioned steps,
        // because V3/V6/V17 rebuild scba_trupps and only the final shape is worth widening.
        SchemaGuard.Reconcile(cn, tx);

        SetVersion(cn, tx, CurrentVersion);
        tx.Commit();
    }

    private static void ApplyV1(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql1 = """
            CREATE TABLE incident_meta (
                id TEXT PRIMARY KEY,
                started_at TEXT NOT NULL,
                state INTEGER NOT NULL,
                incident_number TEXT,
                ils_number TEXT,
                keyword TEXT,
                street TEXT,
                district TEXT,
                status TEXT,
                closed_at TEXT,
                closed_by TEXT
            );
            """;
        Exec(cn, tx, sql1);
        const string sql2 = """
            CREATE TABLE checklist_items (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                text TEXT NOT NULL,
                is_done INTEGER NOT NULL,
                note TEXT
            );
            """;
        Exec(cn, tx, sql2);
        const string sql3 = """
            CREATE TABLE etb_entries (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                timestamp TEXT NOT NULL,
                direction INTEGER NOT NULL,
                from_party TEXT,
                to_party TEXT,
                text TEXT NOT NULL,
                entered_by TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql3);
        const string sql4 = """
            CREATE TABLE role_assignments (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                role TEXT NOT NULL,
                person_name TEXT NOT NULL,
                call_sign TEXT,
                from_time TEXT,
                to_time TEXT
            );
            """;
        Exec(cn, tx, sql4);
        const string sql5 = """
            CREATE TABLE force_units (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                brigade TEXT NOT NULL,
                call_sign TEXT,
                personnel_count INTEGER NOT NULL,
                status TEXT,
                notes TEXT
            );
            """;
        Exec(cn, tx, sql5);
        const string sql6 = """
            CREATE TABLE audit_events (
                ordinal INTEGER PRIMARY KEY,
                at TEXT NOT NULL,
                action TEXT NOT NULL,
                by_operator TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql6);
    }

    private static void ApplyV2(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql7 = """
            CREATE TABLE scba_trupps (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                designation TEXT NOT NULL,
                members TEXT NOT NULL,
                call_sign TEXT,
                task TEXT,
                entry_time TEXT NOT NULL,
                entry_pressure INTEGER NOT NULL,
                max_duration_minutes INTEGER NOT NULL,
                return_pressure_bar INTEGER NOT NULL,
                exit_time TEXT
            );
            """;
        Exec(cn, tx, sql7);
        const string sql8 = """
            CREATE TABLE scba_pressure_readings (
                id TEXT PRIMARY KEY,
                trupp_id TEXT NOT NULL,
                ordinal INTEGER NOT NULL,
                reading_time TEXT NOT NULL,
                bar INTEGER NOT NULL
            );
            """;
        Exec(cn, tx, sql8);
    }

    private static void ApplyV3(SqliteConnection cn, SqliteTransaction tx)
    {
        // Reshape scba_trupps: registration is now separate from going under air. A Trupp gains a
        // registered_at and a nullable start_time/start_pressure (null while on standby), plus a
        // pressure-control interval. Rebuild the table (portable across SQLite versions) and map
        // any existing V2 rows — those were already "under air", so start == entry.
        const string sql9 = """
            CREATE TABLE scba_trupps_v3 (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                designation TEXT NOT NULL,
                members TEXT NOT NULL,
                call_sign TEXT,
                task TEXT,
                registered_at TEXT NOT NULL,
                start_time TEXT,
                start_pressure INTEGER,
                max_duration_minutes INTEGER NOT NULL,
                return_pressure_bar INTEGER NOT NULL,
                pressure_control_interval_minutes INTEGER NOT NULL,
                exit_time TEXT
            );
            """;
        Exec(cn, tx, sql9);
        var migrateTruppsSql = $"""
            INSERT INTO scba_trupps_v3
                (id, ordinal, designation, members, call_sign, task, registered_at, start_time,
                 start_pressure, max_duration_minutes, return_pressure_bar,
                 pressure_control_interval_minutes, exit_time)
            SELECT id, ordinal, designation, members, call_sign, task, entry_time, entry_time,
                   entry_pressure, max_duration_minutes, return_pressure_bar,
                   {AtemschutzTrupp.DefaultPressureControlIntervalMinutes}, exit_time
            FROM scba_trupps;
            """;
        Exec(cn, tx, migrateTruppsSql);
        Exec(cn, tx, "DROP TABLE scba_trupps;");
        Exec(cn, tx, "ALTER TABLE scba_trupps_v3 RENAME TO scba_trupps;");
    }

    private static void ApplyV4(SqliteConnection cn, SqliteTransaction tx)
    {
        // Funktionszuweisung gains the two columns the paper form always had: Abschnitt (the
        // "Zusatz" field) and the person's mobile number. Both are nullable, so widening the
        // table in place is enough — no rebuild-and-copy as in V3.
        SchemaHelpers.AddColumnIfMissing(cn, tx, "role_assignments", "section", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "role_assignments", "phone", "TEXT");
    }

    private static void ApplyV5(SqliteConnection cn, SqliteTransaction tx)
    {
        // Kräfteübersicht counts Atemschutzgeräteträger alongside the crew total. NOT NULL with a
        // default of 0 is safe here: existing rows genuinely have no recorded AGT count, and 0
        // reads the same as "none recorded" for the sum that feeds the header tile.
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "scba_count", "INTEGER NOT NULL DEFAULT 0");
    }

    private static void ApplyV6(SqliteConnection cn, SqliteTransaction tx)
    {
        // A Trupp's crew stops being one free-text string and becomes addressable rows, mirroring
        // how scba_pressure_readings already hangs off a Trupp.
        const string sql10 = """
            CREATE TABLE IF NOT EXISTS scba_trupp_members (
                trupp_id TEXT NOT NULL,
                ordinal INTEGER NOT NULL,
                role INTEGER NOT NULL,
                name TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql10);

        if (!SchemaHelpers.TableExists(cn, tx, "scba_trupps") || !SchemaHelpers.ColumnExists(cn, tx, "scba_trupps", "members"))
        {
            return;
        }

        // Split the old "Müller / Schmidt" convention into rows. The separator was only ever a
        // watermark hint, so anything that does not split cleanly is kept whole as the Truppführer
        // rather than discarded -- an imperfect record beats a lost one, and Rehydrate does not
        // re-validate crew size precisely so that these rows stay loadable.
        var legacy = new List<(string Id, string Members)>();
        using (var read = cn.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = "SELECT id, members FROM scba_trupps;";
            using var r = read.ExecuteReader();
            while (r.Read())
            {
                legacy.Add((r.GetString(0), r.IsDBNull(1) ? string.Empty : r.GetString(1)));
            }
        }

        foreach (var (id, members) in legacy)
        {
            var names = members
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (names.Count == 0)
            {
                names.Add(string.IsNullOrWhiteSpace(members) ? "Unbekannt" : members.Trim());
            }

            for (var i = 0; i < names.Count; i++)
            {
                using var insert = cn.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText =
                    "INSERT INTO scba_trupp_members (trupp_id, ordinal, role, name) VALUES ($t,$o,$r,$n);";
                insert.Parameters.AddWithValue("$t", id);
                insert.Parameters.AddWithValue("$o", i);
                insert.Parameters.AddWithValue("$r", i);
                insert.Parameters.AddWithValue("$n", names[i]);
                insert.ExecuteNonQuery();
            }
        }

        // Drop the members column by rebuilding, exactly as V3 did: portable across SQLite
        // versions, and the explicit DDL keeps the resulting shape visible in the diff.
        const string sql11 = """
            CREATE TABLE scba_trupps_v6 (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                designation TEXT NOT NULL,
                call_sign TEXT,
                task TEXT,
                registered_at TEXT NOT NULL,
                start_time TEXT,
                start_pressure INTEGER,
                max_duration_minutes INTEGER NOT NULL,
                return_pressure_bar INTEGER NOT NULL,
                pressure_control_interval_minutes INTEGER NOT NULL,
                exit_time TEXT
            );
            """;
        Exec(cn, tx, sql11);
        const string sql12 = """
            INSERT INTO scba_trupps_v6
                (id, ordinal, designation, call_sign, task, registered_at, start_time,
                 start_pressure, max_duration_minutes, return_pressure_bar,
                 pressure_control_interval_minutes, exit_time)
            SELECT id, ordinal, designation, call_sign, task, registered_at, start_time,
                   start_pressure, max_duration_minutes, return_pressure_bar,
                   pressure_control_interval_minutes, exit_time
            FROM scba_trupps;
            """;
        Exec(cn, tx, sql12);
        Exec(cn, tx, "DROP TABLE scba_trupps;");
        Exec(cn, tx, "ALTER TABLE scba_trupps_v6 RENAME TO scba_trupps;");
    }

    // Deliberately a no-op: no table changed shape. The bump to 7 exists solely so that a file
    // written by this build -- which may store the new EtbDirection.System (ordinal 3) in
    // etb_entries.direction -- is refused by an older build via the version > CurrentVersion guard
    // in Migrate, instead of silently mis-rendering the unknown ordinal as "3".
    private static void ApplyV7(SqliteConnection cn, SqliteTransaction tx)
    {
    }

    // Adds the generic incident-level timer store. Old files gain the empty table on their next
    // open (Load migrates before reading), so nothing breaks. Keyed by the timer's identity; only
    // the anchor + cadence are stored, live values are recomputed from now (like the SCBA countdowns).
    private static void ApplyV8(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql13 = """
            CREATE TABLE IF NOT EXISTS incident_timers (
                key TEXT PRIMARY KEY,
                cycle_anchor TEXT NOT NULL,
                interval_minutes INTEGER NOT NULL,
                recurring_interval_minutes INTEGER NOT NULL,
                is_running INTEGER NOT NULL
            );
            """;
        Exec(cn, tx, sql13);
    }

    // Checkliste splits into two independent lists (Aufbau/Abbau) with a mandatory flag per item.
    // Existing rows get kind 0 (Aufbau) and is_mandatory 0 (optional) by default — consistent with
    // the Stammdaten template's own back-compat mapping (MasterDataJson.ParseChecklistTemplate).
    private static void ApplyV9(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "checklist_items", "is_mandatory", "INTEGER NOT NULL DEFAULT 0");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "checklist_items", "kind", "INTEGER NOT NULL DEFAULT 0");
    }

    // Adds the metadata store for attached files (#62). Only metadata lives here. The bytes sat in
    // a sibling ".files" folder when this shipped; they now live in incident_file_blobs, and
    // LegacyAttachmentFolder imports an old folder on open.
    private static void ApplyV10(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql14 = """
            CREATE TABLE IF NOT EXISTS incident_files (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                file_name TEXT NOT NULL,
                content_type TEXT NOT NULL,
                size_bytes INTEGER NOT NULL,
                added_at TEXT NOT NULL,
                added_by TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql14);
    }

    // A file's display label, editable independently of its original file_name (#62 follow-up).
    // Nullable: existing rows predate the column, and Load falls back to file_name for those.
    private static void ApplyV11(SqliteConnection cn, SqliteTransaction tx) =>
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_files", "display_name", "TEXT");

    // Preserves every prior version of a manually-edited ETB entry's text, plus who edited it and
    // when -- the ETB itself only ever shows the current text plus a Verlauf affordance; the full
    // history lives in this table (#73).
    private static void ApplyV12(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql15 = """
            CREATE TABLE IF NOT EXISTS etb_entry_edits (
                id TEXT PRIMARY KEY,
                entry_id TEXT NOT NULL,
                ordinal INTEGER NOT NULL,
                previous_text TEXT NOT NULL,
                edited_by TEXT NOT NULL,
                edited_at TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql15);
    }

    // Kräfte gain a Führungskräfte counter and corrigible Stärke (#76). officer_count is NOT NULL
    // with default 0: rows written before the split genuinely have no recorded GF count, and 0/x/x
    // keeps their Gesamtstärke exact. force_unit_edits retains every prior Stärke the same way
    // etb_entry_edits (V12) retains prior ETB wording.
    private static void ApplyV13(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "officer_count", "INTEGER NOT NULL DEFAULT 0");
        const string sql16 = """
            CREATE TABLE IF NOT EXISTS force_unit_edits (
                id TEXT PRIMARY KEY,
                unit_id TEXT NOT NULL,
                ordinal INTEGER NOT NULL,
                previous_officer_count INTEGER NOT NULL,
                previous_personnel_count INTEGER NOT NULL,
                previous_scba_count INTEGER NOT NULL,
                edited_by TEXT NOT NULL,
                edited_at TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql16);
    }

    // Aufgabenliste (#88): one row per task, ordered by ordinal. due_at carries the timer target
    // computed at creation so it survives reopen/crash like every other incident fact; live
    // countdown/overdue display is recomputed from now, exactly like the SCBA timers.
    private static void ApplyV14(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql17 = """
            CREATE TABLE IF NOT EXISTS incident_tasks (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                text TEXT NOT NULL,
                assignee TEXT NOT NULL,
                importance INTEGER NOT NULL,
                urgency INTEGER NOT NULL,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                due_at TEXT NOT NULL,
                completed_at TEXT,
                completed_by TEXT
            );
            """;
        Exec(cn, tx, sql17);
    }

    private static void ApplyV15(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql18 = """
            CREATE TABLE IF NOT EXISTS co_buildings (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                floor_count INTEGER NOT NULL,
                apartments_per_floor INTEGER NOT NULL,
                floor_descriptions TEXT NOT NULL DEFAULT '{}',
                ordinal INTEGER NOT NULL
            );
            """;
        Exec(cn, tx, sql18);
        const string sql19 = """
            CREATE TABLE IF NOT EXISTS co_dwellings (
                id TEXT PRIMARY KEY,
                building_id TEXT NOT NULL,
                floor_ordinal INTEGER NOT NULL,
                apartment_number INTEGER NOT NULL,
                resident_name TEXT,
                status INTEGER NOT NULL,
                key_available INTEGER,
                co_value INTEGER
            );
            """;
        Exec(cn, tx, sql19);
    }

    private static void ApplyV16(SqliteConnection cn, SqliteTransaction tx)
    {
        // Custom column headers (e.g. "Links/Mitte/Rechts") alongside the existing floor
        // descriptions. Nullable-safe default so existing buildings just read back with no overrides.
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_buildings", "apartment_labels", "TEXT NOT NULL DEFAULT '{}'");
    }

    private static void ApplyV17(SqliteConnection cn, SqliteTransaction tx)
    {
        // Truppnummer (auto-assigned, user-editable) and the new Rückzug stage between "im
        // Einsatz" and "abgenommen" (#78). start_pressure is renamed to entry_pressure because
        // it is now captured at Bereitstellen rather than at Start -- a rebuild, like V3/V6,
        // rather than RENAME COLUMN, for portability across SQLite versions.
        // Guards against a rebuild that already happened: a file created fresh (Save always runs
        // the full V1..CurrentVersion chain) already has entry_pressure/trupp_number, so a caller
        // that rolls only the version marker back (as the forward-compat tests do) must not blow
        // up trying to rebuild from a start_pressure column that is already gone.
        if (!SchemaHelpers.TableExists(cn, tx, "scba_trupps") ||
            !SchemaHelpers.ColumnExists(cn, tx, "scba_trupps", "start_pressure"))
        {
            return;
        }

        const string sql20 = """
            CREATE TABLE scba_trupps_v17 (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                trupp_number INTEGER NOT NULL,
                designation TEXT NOT NULL,
                call_sign TEXT,
                task TEXT,
                registered_at TEXT NOT NULL,
                start_time TEXT,
                entry_pressure INTEGER,
                withdraw_time TEXT,
                max_duration_minutes INTEGER NOT NULL,
                return_pressure_bar INTEGER NOT NULL,
                pressure_control_interval_minutes INTEGER NOT NULL,
                exit_time TEXT
            );
            """;
        Exec(cn, tx, sql20);

        // Backfill trupp_number from the existing registration-order "ordinal" (+1, since ordinal
        // is 0-based) so pre-existing rows get stable, unique, sequential numbers instead of all
        // colliding on the same value -- a fresh Incident.AddScbaTrupp rejects a duplicate the
        // moment one more Trupp is added to an old file.
        const string sql21 = """
            INSERT INTO scba_trupps_v17
                (id, ordinal, trupp_number, designation, call_sign, task, registered_at, start_time,
                 entry_pressure, withdraw_time, max_duration_minutes, return_pressure_bar,
                 pressure_control_interval_minutes, exit_time)
            SELECT id, ordinal, ordinal + 1, designation, call_sign, task, registered_at, start_time,
                   start_pressure, NULL, max_duration_minutes, return_pressure_bar,
                   pressure_control_interval_minutes, exit_time
            FROM scba_trupps;
            """;
        Exec(cn, tx, sql21);
        Exec(cn, tx, "DROP TABLE scba_trupps;");
        Exec(cn, tx, "ALTER TABLE scba_trupps_v17 RENAME TO scba_trupps;");
    }

    // Kräfte gain a Zugführer counter, distinct from Führungskraft (#216): Stärke becomes
    // ZF/GF/Mannschaft/Gesamt. zugfuehrer_count is NOT NULL with default 0, exactly like
    // officer_count's V13 backfill -- existing rows read as "kein ZF erfasst".
    private static void ApplyV18(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "zugfuehrer_count", "INTEGER NOT NULL DEFAULT 0");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_unit_edits", "previous_zugfuehrer_count", "INTEGER NOT NULL DEFAULT 0");
    }

    // Building.UndergroundFloorCount (#218): Untergeschosse below EG, stored the same way as the
    // other #76-era additive columns -- NOT NULL with a 0 default, so existing buildings read
    // back with no basement.
    private static void ApplyV19(SqliteConnection cn, SqliteTransaction tx) =>
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_buildings", "underground_floor_count", "INTEGER NOT NULL DEFAULT 0");

    // Per-floor Wohnungen-count overrides (#265): a floor with no entry here still uses
    // apartments_per_floor, so existing buildings read back unchanged.
    private static void ApplyV20(SqliteConnection cn, SqliteTransaction tx) =>
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_buildings", "apartment_counts", "TEXT NOT NULL DEFAULT '{}'");

    // Save's DELETE list omitted "force_unit_edits" until now, so every save re-inserted the
    // unit's whole Wert-Historie on top of what was already on disk (fix accompanying this
    // migration) -- a file saved N times carries N copies of every edit. Keep the earliest-rowid
    // row per (unit_id, ordinal), which is the original write; later rowids are the duplicates
    // stacked up by repeated saves.
    private static void ApplyV21(SqliteConnection cn, SqliteTransaction tx) =>
        Exec(cn, tx, "DELETE FROM force_unit_edits WHERE rowid NOT IN (SELECT MIN(rowid) FROM force_unit_edits GROUP BY unit_id, ordinal);");

    // The Sicherheitstrupp standing by for a Trupp (#399), as a link to another row of this same
    // table. Additive and nullable, so an older file reads back with no Sicherheitstrupp recorded
    // -- which is exactly what was true of it before the column existed. Deliberately no FOREIGN
    // KEY: Save is wipe-and-rewrite, so a constraint would fire on the intermediate state while the
    // rows are being re-inserted, and the load path tolerates a dangling id by design.
    private static void ApplyV22(SqliteConnection cn, SqliteTransaction tx) =>
        SchemaHelpers.AddColumnIfMissing(cn, tx, "scba_trupps", "safety_trupp_id", "TEXT");

    /// <summary>
    /// Gives the file its own list of Checklisten, so an Einsatz is no longer limited to the two
    /// the <c>kind</c> column could name and knows what each of its lists is called.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The titles matter beyond display: the PDF export, a joined sync device and this file
    /// reopened months from now all need to name a list without reaching for Stammdaten, which
    /// may since have renamed or deleted the template it came from.
    /// </para>
    /// <para>
    /// A list row is created only where items actually exist. A file whose Abbau list was never
    /// filled therefore loses its permanently-empty ABBAU tab rather than carrying it forever.
    /// </para>
    /// <para>
    /// <c>list_id</c> is nullable with no default on purpose. A <c>NOT NULL DEFAULT '&lt;aufbau
    /// guid&gt;'</c> would silently file every future orphan row under Aufbau; nullable still
    /// satisfies <see cref="SchemaGuard"/>'s repairability rule, and the reader treats a null as
    /// Aufbau exactly once, where that decision is visible.
    /// </para>
    /// <para>
    /// <c>kind</c> is kept, dormant. Dropping a column here means rebuilding the table (V3/V6/V17
    /// are the only precedent), which is not worth it for one integer nothing reads —
    /// <c>incident_meta.ils_number</c> made the same call. The <c>version &gt; CurrentVersion</c>
    /// guard already refuses a downgrade, so a stale <c>kind</c> can never be misread.
    /// </para>
    /// </remarks>
    private static void ApplyV23(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS checklist_lists (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL DEFAULT 0,
                title TEXT NOT NULL DEFAULT ''
            );
            """;
        Exec(cn, tx, sql);
        SchemaHelpers.AddColumnIfMissing(cn, tx, "checklist_items", "list_id", "TEXT");

        // A file that has no checklist_items at all has nothing to back-fill from, and the
        // backfill below would fail on "no such table" rather than doing nothing. That is not
        // only a fixture concern: SchemaGuard exists precisely because a file can reach this
        // build missing a table this lineage assumes, and a migration that throws there leaves it
        // unopenable.
        if (!SchemaHelpers.TableExists(cn, tx, "checklist_items"))
        {
            return;
        }

        // "D" format, lowercase and dashed -- the same form Guid.ToString() writes everywhere else
        // in this file, so Guid.Parse reads these back as the ids ChecklistDefaults froze.
        var aufbau = ChecklistDefaults.AufbauListId.ToString();
        var abbau = ChecklistDefaults.AbbauListId.ToString();

        var backfill = $"""
            INSERT OR IGNORE INTO checklist_lists (id, ordinal, title)
              SELECT '{aufbau}', 0, '{ChecklistDefaults.AufbauTitle}'
              WHERE EXISTS (SELECT 1 FROM checklist_items WHERE kind = 0);
            INSERT OR IGNORE INTO checklist_lists (id, ordinal, title)
              SELECT '{abbau}', 1, '{ChecklistDefaults.AbbauTitle}'
              WHERE EXISTS (SELECT 1 FROM checklist_items WHERE kind = 1);
            UPDATE checklist_items SET list_id = '{aufbau}' WHERE list_id IS NULL AND kind = 0;
            UPDATE checklist_items SET list_id = '{abbau}'  WHERE list_id IS NULL AND kind = 1;
            """;
        Exec(cn, tx, backfill);
    }

    // Per-Wohnung CO measurement history (#424). Old files gain the empty table on their next
    // open (Load migrates before reading) and nothing is backfilled: the readings a pre-#424
    // incident took survive only as German ETB prose, and matching that text back to a
    // (building, floor, apartment) triple would have to guess past renamed buildings and the
    // Links/Mitte/Rechts labels. An invented timestamp is worse than an honest gap.
    //
    // The bump also does ApplyV7's job: a file written by this build may carry the new
    // EtbDirection.Measurement (ordinal 4) in etb_entries.direction, and the
    // version > CurrentVersion guard in Migrate is what stops an older build rendering that
    // unknown ordinal as "4".
    //
    // One row per reading, not one column per gas: #410 turns the single CO value into up to six
    // named gas slots, and it extends this table with gas_slot/unit via AddColumnIfMissing
    // without touching the row shape. Deliberately no UNIQUE (dwelling_id, measured_at) -- those
    // six slots will share one timestamp.
    private static void ApplyV24(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql24 = """
            CREATE TABLE IF NOT EXISTS co_readings (
                id TEXT PRIMARY KEY,
                dwelling_id TEXT NOT NULL,
                ordinal INTEGER NOT NULL,
                measured_at TEXT NOT NULL,
                value INTEGER,
                recorded_by TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql24);
    }

    // The Beteiligte: people involved in the Einsatz who are not forces (house owner, vehicle
    // owner, police contact). Ordinal keeps the creation order, as incident_tasks does.
    private static void ApplyV25(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql25 = """
            CREATE TABLE IF NOT EXISTS involved_parties (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                name TEXT NOT NULL,
                phone TEXT,
                notes TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            """;
        Exec(cn, tx, sql25);
    }

    // Hausnummer, PLZ and Ort next to Straße and Ortsteil (#401), for an Einsatz outside the home
    // Gemeinde. All nullable: an older file opens with them blank and reads exactly as before.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open, so no
    // mutant here can change the file's final shape (see the call site).
    private static void ApplyV26(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "house_number", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "postal_code", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "place", "TEXT");

        // Stryker restore all
    }

    // The Wohnung a Beteiligte/r was found in (#702): its co_dwellings id, with no foreign key, and
    // a copy of where it was, so the entry still reads once the Wohnung is gone. Both nullable: an
    // older file reads as "no Wohnung".
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV27(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "involved_parties", "dwelling_id", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "involved_parties", "dwelling_label", "TEXT");

        // Stryker restore all
    }

    // Where a Beteiligte/r is now, after the evacuation, and since when. Both nullable: an older
    // file reads as "Aufenthaltsort not known".
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV28(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "involved_parties", "whereabouts", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "involved_parties", "whereabouts_at", "TEXT");

        // Stryker restore all
    }

    // The ETB entry an Aufgabe was given out from. Additive and nullable: an older file's tasks
    // read back unlinked, which is what they were. No FOREIGN KEY, for the reason ApplyV22 gives.
    // Stryker disable all : SchemaGuard.Reconcile adds this same column on every open (see V26).
    private static void ApplyV29(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_tasks", "source_entry_id", "TEXT");

        // Stryker restore all
    }

    // The Lagemeldungen (#592): drafts and sent reports. number, sent_at and sent_by stay NULL
    // while a report is a draft. Ordinal keeps the creation order, as involved_parties does.
    private static void ApplyV30(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql30 = """
            CREATE TABLE IF NOT EXISTS situation_reports (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                number INTEGER,
                reporter TEXT,
                location TEXT,
                situation TEXT,
                measures TEXT,
                units TEXT,
                requests TEXT,
                created_by TEXT NOT NULL,
                created_at TEXT NOT NULL,
                sent_at TEXT,
                sent_by TEXT,
                etb_entry_id TEXT
            );
            """;
        Exec(cn, tx, sql30);
    }

    // The attachment bytes move into the Einsatzdatei: one row per stored file, outside the tables
    // IncidentRepository rewrites on save.
    private static void ApplyV31(SqliteConnection cn, SqliteTransaction tx) =>
        IncidentFileBlobs.EnsureTable(cn, tx);

    // Where a Trupp said it was at a Druckabfrage. Additive and nullable: an older file's readings
    // read back without an Ort, which is what they were.
    // Stryker disable all : SchemaGuard.Reconcile adds this same column on every open (see V26).
    private static void ApplyV32(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "scba_pressure_readings", "location", "TEXT");

        // Stryker restore all
    }

    // The Ausgabeliste: every Gerät the ELW handed out, to whom, and when it came back.
    // returned_at and returned_by stay NULL while the Gerät is out. Ordinal keeps the issue order,
    // as involved_parties does.
    private static void ApplyV33(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql33 = """
            CREATE TABLE IF NOT EXISTS issued_items (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                device TEXT NOT NULL,
                issued_to TEXT NOT NULL,
                issued_to_phone TEXT,
                issued_to_details TEXT,
                remark TEXT,
                issued_by TEXT NOT NULL,
                issued_at TEXT NOT NULL,
                returned_at TEXT,
                returned_by TEXT
            );
            """;
        Exec(cn, tx, sql33);
    }

    // The Führungsorganisation (Abschnitte, Bereitstellung, partner Einsatzleitungen) and where each
    // unit and Funktion sits in it. Placement ids carry no foreign key, as V22's safety_trupp_id: an
    // older file reads as "nicht zugeordnet", and a node a foreign build left dangling is shown as
    // unknown rather than refused. The Einsatzleitung's own post lives on incident_meta.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV34(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql34 = """
            CREATE TABLE IF NOT EXISTS command_nodes (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                kind TEXT NOT NULL,
                name TEXT NOT NULL,
                parent_id TEXT,
                auftrag TEXT,
                standort TEXT,
                funkgruppe TEXT,
                rufname TEXT,
                telefon TEXT,
                dissolved_at TEXT
            );
            """;
        Exec(cn, tx, sql34);
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "node_id", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "role_assignments", "node_id", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "role_assignments", "slot", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "fuehrungsstufe", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_standort", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_rufname", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_telefon", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_funkgruppe", "TEXT");

        // Stryker restore all
    }

    // The Schlüsselnummer of a key handed over at a CO-Messung. Additive and nullable: an older
    // file's Wohnungen read back without one, which is what they had.
    // Stryker disable all : SchemaGuard.Reconcile adds this same column on every open (see V26).
    private static void ApplyV35(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_dwellings", "key_number", "TEXT");

        // Stryker restore all
    }

    // The Lagekarte: where the Einsatzort is marked and where each unit stands. Additive and
    // nullable: an older file's Einsatz and units read back as not on the map, which they were not.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV36(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "location_lat", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "location_lon", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "position_lat", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "position_lon", "REAL");

        // Stryker restore all
    }

    // Per-Einsatz rail overrides: a JSON object of rail key to shown/hidden, null for none. Additive
    // and nullable: an older file's Einsatz reads back with the Stammdaten layout unchanged.
    // Stryker disable all : SchemaGuard.Reconcile adds this same column on every open (see V26).
    private static void ApplyV37(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "nav_overrides", "TEXT");

        // Stryker restore all
    }

    // The Führungsfahrzeug of the Einsatzleitung and of each node (#829), as its Funkrufname.
    // Additive and nullable: an older file's Führungsstellen read back with none, which is all they had.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV40(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_fuehrungsfahrzeug", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "fuehrungsfahrzeug", "TEXT");

        // Stryker restore all
    }

    // TMO and DMO Funkgruppen on every Führungsstelle (#878). The single Funkgruppe an Abschnitt,
    // Unterabschnitt or Bereitstellung still holds moves into its kind the way V38 moved a partner's,
    // and is cleared. A row that already has Funkgruppen, as one a parallel build wrote may, gets the
    // single one added to them. Only when that kind is already full does the row keep it as it is,
    // because there is no room to put it.
    private static void ApplyV41(SqliteConnection cn, SqliteTransaction tx)
    {
        // Stryker disable once all : SchemaGuard.Reconcile adds this same column on every open (see V26).
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "funkgruppen", "TEXT");
        if (!SchemaHelpers.ColumnExists(cn, tx, "command_nodes", "funkgruppe"))
        {
            return;
        }

        var rows = new List<(string Id, string Value, string? Groups)>();
        using (var read = cn.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = "SELECT id, funkgruppe, funkgruppen FROM command_nodes WHERE funkgruppe IS NOT NULL;";
            using var r = read.ExecuteReader();
            while (r.Read())
            {
                rows.Add((r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)));
            }
        }

        foreach (var (id, value, groups) in rows)
        {
            var single = FunkgruppenFromSingle(value);
            var held = FunkgruppenJson.Read(groups);
            var merged = Domain.Leadership.Funkgruppen.FromRecord(held.Tmo.Concat(single.Tmo), held.Dmo.Concat(single.Dmo));
            if (!single.Tmo.All(merged.Tmo.Contains) || !single.Dmo.All(merged.Dmo.Contains))
            {
                continue;
            }

            using var write = cn.CreateCommand();
            write.Transaction = tx;
            write.CommandText = "UPDATE command_nodes SET funkgruppen = $g, funkgruppe = NULL WHERE id = $id;";
            write.Parameters.AddWithValue("$g", (object?)FunkgruppenJson.Write(merged) ?? DBNull.Value);
            write.Parameters.AddWithValue("$id", id);
            write.ExecuteNonQuery();
        }
    }

    // Kartenebenen: GeoJSON files imported onto the Lagekarte. The geometry stays in the file, which
    // is an ordinary incident_files row; this table only says which file is an Ebene and what its
    // import recorded. An older file has no Ebenen, which is what it had.
    private static void ApplyV42(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql42 = """
            CREATE TABLE IF NOT EXISTS map_overlays (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                file_id TEXT NOT NULL,
                name TEXT NOT NULL,
                imported_at TEXT NOT NULL,
                imported_by TEXT NOT NULL,
                frame_count INTEGER NOT NULL DEFAULT 1,
                first_time TEXT,
                last_time TEXT
            );
            """;
        Exec(cn, tx, sql42);
    }

    // The taktisches Zeichen of a unit on the Lagekarte: its Fahrzeugtyp, and how far its sign was
    // moved from the pin. Additive and nullable: an older file's units read back with the bare
    // Kraftfahrzeug sign at its default place, which is all they ever had.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV39(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "vehicle_type", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "label_dx", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "force_units", "label_dy", "REAL");

        // Stryker restore all
    }

    // An Einsatzleitung's TMO and DMO Funkgruppen (#828), our own and each partner's, as the JSON
    // FunkgruppenJson writes. The single Funkgruppe they had moves in, its kind read from the "DMO "
    // or "TMO " the Stammdaten suggestion began with (TMO when it says neither), and is cleared. The
    // Abschnitte keep theirs until V41. el_funkgruppe stays as a column nothing reads: SchemaGuard never drops.
    private static void ApplyV38(SqliteConnection cn, SqliteTransaction tx)
    {
        // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "el_funkgruppen", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "funkgruppen", "TEXT");

        // Stryker restore all
        // A file older than V34, or a test's partial schema, has neither table to move from.
        if (SchemaHelpers.ColumnExists(cn, tx, "incident_meta", "el_funkgruppe"))
        {
            MoveSingleFunkgruppe(
                cn,
                tx,
                "SELECT id, el_funkgruppe FROM incident_meta WHERE el_funkgruppe IS NOT NULL;",
                "UPDATE incident_meta SET el_funkgruppen = $g, el_funkgruppe = NULL WHERE id = $id;");
        }

        if (SchemaHelpers.ColumnExists(cn, tx, "command_nodes", "funkgruppe"))
        {
            MoveSingleFunkgruppe(
                cn,
                tx,
                "SELECT id, funkgruppe FROM command_nodes WHERE kind = 'partner' AND funkgruppe IS NOT NULL;",
                "UPDATE command_nodes SET funkgruppen = $g, funkgruppe = NULL WHERE id = $id;");
        }
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: both statements are compile-time constants from ApplyV38; values use bound parameters.")]
    private static void MoveSingleFunkgruppe(SqliteConnection cn, SqliteTransaction tx, string select, string update)
    {
        var rows = new List<(string Id, string Value)>();
        using (var read = cn.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = select;
            using var r = read.ExecuteReader();
            while (r.Read())
            {
                rows.Add((r.GetString(0), r.GetString(1)));
            }
        }

        foreach (var (id, value) in rows)
        {
            using var write = cn.CreateCommand();
            write.Transaction = tx;
            write.CommandText = update;
            write.Parameters.AddWithValue("$g", (object?)FunkgruppenJson.Write(FunkgruppenFromSingle(value)) ?? DBNull.Value);
            write.Parameters.AddWithValue("$id", id);
            write.ExecuteNonQuery();
        }
    }

    internal static Domain.Leadership.Funkgruppen FunkgruppenFromSingle(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length > Domain.Leadership.CommandNode.MaxTextLength)
        {
            return Domain.Leadership.Funkgruppen.Empty;
        }

        if (trimmed.StartsWith("DMO ", StringComparison.OrdinalIgnoreCase))
        {
            return new(null, [trimmed[4..].Trim()]);
        }

        return new([trimmed.StartsWith("TMO ", StringComparison.OrdinalIgnoreCase) ? trimmed[4..].Trim() : trimmed], null);
    }

    // #410: up to eight gases instead of one CO value. The incident gets its own gas table -- a
    // copy of the Stammdaten list, never a reference into it -- and the current values move into a
    // per-gas JSON map on co_dwellings, the shape floor_descriptions already has. Readings gain the
    // gas they belong to and a decimal value kept as invariant text (20.9 Vol-% O2 is not an
    // INTEGER). Every file from before carries exactly one gas, CO, with the bands the app always
    // used: this step writes that gas and moves co_value and the Messreihe onto it, so nothing is
    // lost and nothing reads as an unnamed gas. co_value and co_readings.value stay where they are,
    // unread: SchemaGuard never drops a column, and neither does a migration here.
    private static void ApplyV43(SqliteConnection cn, SqliteTransaction tx)
    {
        const string sql43 = """
            CREATE TABLE IF NOT EXISTS co_gases (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                name TEXT NOT NULL,
                unit TEXT NOT NULL DEFAULT '',
                direction INTEGER NOT NULL DEFAULT 0,
                elevated TEXT,
                dangerous TEXT,
                lethal TEXT,
                plausible_up_to TEXT
            );
            """;
        Exec(cn, tx, sql43);
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_dwellings", "gas_values", "TEXT NOT NULL DEFAULT '{}'");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_readings", "gas_id", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_readings", "measured_value", "TEXT");

        // Each backfill only where its table exists, the way AddColumnIfMissing skips a missing
        // table: a file need not carry every table an older step would have created.
        // The values are GasDefinition.LegacyCo's, not DefaultCo's: an old file keeps its old bands.
        const string legacyGas = """
            INSERT INTO co_gases (id, ordinal, name, unit, direction, elevated, dangerous, lethal, plausible_up_to)
                SELECT $id, 0, 'CO', 'ppm', 0, '30', '200', '800', '2000'
                WHERE EXISTS (SELECT 1 FROM co_buildings) AND NOT EXISTS (SELECT 1 FROM co_gases);
            """;
        const string legacyValues = "UPDATE co_dwellings SET gas_values = json_object($id, CAST(co_value AS TEXT)) WHERE co_value IS NOT NULL;";
        const string legacyReadings = "UPDATE co_readings SET gas_id = $id, measured_value = CAST(value AS TEXT) WHERE gas_id IS NULL;";
        const string legacyReadingsWithoutValue = "UPDATE co_readings SET gas_id = $id WHERE gas_id IS NULL;";
        if (SchemaHelpers.TableExists(cn, tx, "co_buildings"))
        {
            ExecWithLegacyCoId(cn, tx, legacyGas);
        }

        // A source column a parallel branch's build left out has nothing to move, and SchemaGuard
        // only repairs it after this step has run: reading it here would fail the whole open.
        if (SchemaHelpers.ColumnExists(cn, tx, "co_dwellings", "co_value"))
        {
            ExecWithLegacyCoId(cn, tx, legacyValues);
        }

        if (SchemaHelpers.TableExists(cn, tx, "co_readings"))
        {
            // Without its value a reading still belongs to the CO gas; one without a gas id would be
            // dropped on load.
            ExecWithLegacyCoId(
                cn,
                tx,
                SchemaHelpers.ColumnExists(cn, tx, "co_readings", "value") ? legacyReadings : legacyReadingsWithoutValue);
        }
    }

    // The channel to the Leitstelle and the Einsatzleitung holding the Lageführung (#926). Additive
    // and nullable: an older file reads back with no channel and the Feuerwehr in the lead.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV44(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "dispatch_channel", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "incident_meta", "lagefuehrung_node_id", "TEXT");

        // Stryker restore all
    }

    // A falling gas's enrichment limit, "Anreicherung ab" (#927). Additive and nullable: a gas
    // from an older file has none, so its O2 reads exactly as it did.
    // Stryker disable all : SchemaGuard.Reconcile adds this same column on every open (see V26).
    private static void ApplyV45(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "co_gases", "upper_alarm", "TEXT");

        // Stryker restore all
    }

    // Raster Kartenebenen, the Luftbild and the Flurstücksgrenzen: what kind of file an Ebene is,
    // the box an image lies in, and the licence line copied at the download. Additive: an older
    // file's Ebenen read back as GeoJSON without a box, which is all they ever were.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV46(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "kind", "INTEGER NOT NULL DEFAULT 0");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "west", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "south", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "east", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "north", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "attribution", "TEXT");

        // Stryker restore all
    }

    // The Einsatzabschnitt an ETB entry belongs to (#971): its id, for the quick filter, and its
    // label as it read at assignment, so the entry still reads the same once the Abschnitt is
    // renamed or dissolved. Additive and nullable: an older entry reads back with no Abschnitt.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV47(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "etb_entries", "section_id", "TEXT");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "etb_entries", "section_name", "TEXT");

        // Stryker restore all
    }

    // Where a Bereitstellungsraum stands on the Lagekarte, and how far its sign was moved (#966), in
    // the same columns force_units uses. Additive and nullable: an older file's nodes read back off the map.
    // Stryker disable all : SchemaGuard.Reconcile adds these same columns on every open (see V26).
    private static void ApplyV48(SqliteConnection cn, SqliteTransaction tx)
    {
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "position_lat", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "position_lon", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "label_dx", "REAL");
        SchemaHelpers.AddColumnIfMissing(cn, tx, "command_nodes", "label_dy", "REAL");

        // Stryker restore all
    }

    // Von and An of an ETB entry become editable, so an edit records the pair it replaced next to
    // the text. Every edit written before could only have changed the text, so its prior Von and
    // An are the entry's own: the backfill is exact, not a guess.
    // Each column is backfilled only when it is added here: one that already exists holds prior
    // values a build at 49 wrote, and those must not be overwritten.
    // A foreign file can lack the entry's own from_party/to_party: SchemaGuard adds them after this
    // step, so the backfill skips a missing source and the prior value stays NULL.
    private static void ApplyV49(SqliteConnection cn, SqliteTransaction tx)
    {
        if (!SchemaHelpers.TableExists(cn, tx, "etb_entry_edits") || !SchemaHelpers.TableExists(cn, tx, "etb_entries"))
        {
            return;
        }

        if (!SchemaHelpers.ColumnExists(cn, tx, "etb_entry_edits", "previous_from"))
        {
            SchemaHelpers.AddColumnIfMissing(cn, tx, "etb_entry_edits", "previous_from", "TEXT");
            if (SchemaHelpers.ColumnExists(cn, tx, "etb_entries", "from_party"))
            {
                Exec(cn, tx, """
                    UPDATE etb_entry_edits SET
                        previous_from = (SELECT from_party FROM etb_entries WHERE etb_entries.id = etb_entry_edits.entry_id);
                    """);
            }
        }

        if (!SchemaHelpers.ColumnExists(cn, tx, "etb_entry_edits", "previous_to"))
        {
            SchemaHelpers.AddColumnIfMissing(cn, tx, "etb_entry_edits", "previous_to", "TEXT");
            if (SchemaHelpers.ColumnExists(cn, tx, "etb_entries", "to_party"))
            {
                Exec(cn, tx, """
                    UPDATE etb_entry_edits SET
                        previous_to = (SELECT to_party FROM etb_entries WHERE etb_entries.id = etb_entry_edits.entry_id);
                    """);
            }
        }
    }

    // The taktische Zeichen placed on the Lagekarte (#1079). An older file has none, which is what it had.
    private static void ApplyV50(SqliteConnection cn, SqliteTransaction tx) =>
        Exec(cn, tx, """
            CREATE TABLE IF NOT EXISTS map_signs (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                sign_key TEXT NOT NULL,
                name TEXT NOT NULL,
                position_lat REAL NOT NULL,
                position_lon REAL NOT NULL,
                placed_at TEXT NOT NULL,
                placed_by TEXT NOT NULL,
                is_suspected INTEGER NOT NULL DEFAULT 0,
                is_acute INTEGER NOT NULL DEFAULT 0,
                rotation INTEGER NOT NULL DEFAULT 0
            );
            """);

    // The figures of a Schlauchstrecke imported as GPX, as a JSON object, for the Bericht. Additive
    // and nullable: an older file's Ebenen read back without any, which is what they are.
    // Stryker disable once all : see the call.
    private static void ApplyV51(SqliteConnection cn, SqliteTransaction tx) =>
        SchemaHelpers.AddColumnIfMissing(cn, tx, "map_overlays", "hose_line", "TEXT");

    // The lines and areas drawn on the Lagekarte (#1102), their points as JSON. An older file has
    // none, which is what it had.
    private static void ApplyV52(SqliteConnection cn, SqliteTransaction tx) =>
        Exec(cn, tx, """
            CREATE TABLE IF NOT EXISTS map_sketches (
                id TEXT PRIMARY KEY,
                ordinal INTEGER NOT NULL,
                sketch_key TEXT NOT NULL,
                name TEXT NOT NULL,
                label TEXT,
                is_area INTEGER NOT NULL DEFAULT 0,
                points TEXT NOT NULL,
                drawn_at TEXT NOT NULL,
                drawn_by TEXT NOT NULL,
                is_planned INTEGER NOT NULL DEFAULT 0,
                is_reversed INTEGER NOT NULL DEFAULT 0,
                has_arrows INTEGER NOT NULL DEFAULT 0
            );
            """);

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is migration data built from compile-time constants; the gas id is a bound parameter.")]
    private static void ExecWithLegacyCoId(SqliteConnection cn, SqliteTransaction tx, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", Domain.CoMeasurement.IncidentGas.LegacyCoId.ToString());
        cmd.ExecuteNonQuery();
    }

    private static void SetVersion(SqliteConnection cn, SqliteTransaction tx, int version)
    {
        Exec(cn, tx, "DELETE FROM schema_version;");
        using var cmd = cn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO schema_version (version) VALUES ($v);";
        cmd.Parameters.AddWithValue("$v", version);
        cmd.ExecuteNonQuery();
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is migration DDL/data built from compile-time constants; values use bound parameters.")]
    private static void Exec(SqliteConnection cn, SqliteTransaction tx, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
