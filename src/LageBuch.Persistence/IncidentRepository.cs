using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using LageBuch.Domain;
using LageBuch.Domain.Leadership;
using LageBuch.Persistence.MasterData;
using LageBuch.Persistence.Sqlite;
using Microsoft.Data.Sqlite;

namespace LageBuch.Persistence;

public sealed class IncidentRepository
{
    private const string Iso = "O";

    // Files this process has already brought up to the current schema, by full path. Save runs on
    // every mutation, and Migrate reconciles the whole schema each time it runs (see SchemaGuard) --
    // work that cannot find anything new on a file this process migrated a moment ago. The shortcut
    // trusts the file for the rest of the process; Load always migrates, and a save that fails
    // without migrating forgets the path and retries with it (issue #290).
    private static readonly ConcurrentDictionary<string, byte> MigratedPaths = new(StringComparer.Ordinal);

    public static void Save(string path, Incident incident)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(incident);
        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath) && MigratedPaths.ContainsKey(fullPath))
        {
            try
            {
                Write(path, incident, migrate: false);
                return;
            }
            catch (SqliteException)
            {
                // Not swallowed: the file changed behind this process's back -- deleted, or
                // rewritten by another build -- so catch up on the skipped migration and write
                // again below. A failure there propagates to the caller.
                MigratedPaths.TryRemove(fullPath, out _);
            }
        }

        Write(path, incident, migrate: true);
        MigratedPaths[fullPath] = 0;
    }

    private static void Write(string path, Incident incident, bool migrate)
    {
        using var cn = SqliteConnectionFactory.OpenReadWrite(path);
        if (migrate)
        {
            Migrations.Migrate(cn);
        }

        using var tx = cn.BeginTransaction();
        using var inserts = new InsertCommands(cn, tx);

        // incident_file_blobs is deliberately absent: it holds the attachment bytes, which no save
        // rewrites. IncidentFileStore owns that table; clearing it here would drop every photo on
        // each incident save and make the save cost as much as the attachments weigh.
        foreach (var table in new[]
                 {
                    "incident_meta", "checklist_items", "checklist_lists", "etb_entries", "etb_entry_edits",
                    "role_assignments", "force_units", "force_unit_edits", "scba_trupps",
                    "scba_trupp_members", "scba_pressure_readings", "audit_events",
                    "incident_timers", "incident_files", "incident_tasks",
                    "co_buildings", "co_dwellings", "co_readings", "co_gases", "involved_parties", "situation_reports",
                    "issued_items", "command_nodes", "map_overlays", "map_signs", "map_sketches",
                 })
        {
            Exec(cn, tx, $"DELETE FROM {table};");
        }

        Run(
            inserts,
            "INSERT INTO incident_meta (id, started_at, state, incident_number, ils_number, keyword, street, district, status, closed_at, closed_by, house_number, postal_code, place, el_standort, el_rufname, el_telefon, el_funkgruppen, location_lat, location_lon, nav_overrides, el_fuehrungsfahrzeug, dispatch_channel, lagefuehrung_node_id) " + "VALUES ($id,$started,$state,$num,$ils,$kw,$street,$district,$status,$closedAt,$closedBy,$houseNumber,$postalCode,$place,$elStandort,$elRufname,$elTelefon,$elFunkgruppen,$lat,$lon,$navOverrides,$elFahrzeug,$dispatchChannel,$lagefuehrung);",
            p =>
            {
                p("$id", incident.Id.ToString());
                p("$started", incident.StartedAt.ToString(Iso));
                p("$state", (int)incident.State);
                p("$num", (object?)incident.IncidentNumber?.Value ?? DBNull.Value);

                // ils_number is retired: the complete Einsatznummer lives in incident_number now.
                // The column is kept (dormant) so the schema is unchanged; always written null.
                p("$ils", DBNull.Value);
                p("$kw", (object?)incident.Keyword ?? DBNull.Value);
                p("$street", (object?)incident.Street ?? DBNull.Value);
                p("$district", (object?)incident.District ?? DBNull.Value);
                p("$status", (object?)incident.Status ?? DBNull.Value);
                p("$closedAt", (object?)incident.ClosedAt?.ToString(Iso) ?? DBNull.Value);
                p("$closedBy", (object?)incident.ClosedBy ?? DBNull.Value);
                p("$houseNumber", (object?)incident.HouseNumber ?? DBNull.Value);
                p("$postalCode", (object?)incident.PostalCode ?? DBNull.Value);
                p("$place", (object?)incident.Place ?? DBNull.Value);
                p("$elStandort", (object?)incident.LeadershipPost.Standort ?? DBNull.Value);
                p("$elRufname", (object?)incident.LeadershipPost.Rufname ?? DBNull.Value);
                p("$elTelefon", (object?)incident.LeadershipPost.Telefon ?? DBNull.Value);
                p("$elFunkgruppen", (object?)FunkgruppenJson.Write(incident.LeadershipPost.Funkgruppen) ?? DBNull.Value);
                p("$lat", (object?)incident.Location?.Latitude ?? DBNull.Value);
                p("$lon", (object?)incident.Location?.Longitude ?? DBNull.Value);
                p("$navOverrides", (object?)NavOverridesJson.Write(incident.NavOverrides) ?? DBNull.Value);
                p("$elFahrzeug", (object?)incident.LeadershipPost.Fuehrungsfahrzeug ?? DBNull.Value);
                p("$dispatchChannel", (object?)incident.DispatchChannel ?? DBNull.Value);
                p("$lagefuehrung", (object?)incident.LagefuehrungNodeId?.ToString() ?? DBNull.Value);
            });

        for (var i = 0; i < incident.Checklists.Count; i++)
        {
            WriteChecklist(inserts, incident.Checklists[i], ordinal: i);
        }

        WriteJournal(inserts, incident);
        WriteRoles(inserts, incident);
        WriteForces(inserts, incident);
        WriteScbaTrupps(inserts, incident);
        WriteAudit(inserts, incident);
        WriteTimers(inserts, incident);
        WriteFiles(inserts, incident);
        WriteCoBuildings(inserts, incident);
        WriteCoGases(inserts, incident);
        WriteCoDwellings(inserts, incident);
        WriteTasks(inserts, incident);
        WriteInvolvedParties(inserts, incident);
        WriteSituationReports(inserts, incident);
        WriteIssuedItems(inserts, incident);
        WriteCommandNodes(inserts, incident);
        WriteMapOverlays(inserts, incident);
        WriteMapSigns(inserts, incident);
        WriteMapSketches(inserts, incident);

        tx.Commit();
    }

    private static void WriteJournal(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Journal.Count; i++)
        {
            var e = incident.Journal[i];
            Run(
                inserts,
                "INSERT INTO etb_entries (id, ordinal, timestamp, direction, from_party, to_party, text, entered_by, section_id, section_name) VALUES ($id,$o,$ts,$dir,$from,$to,$txt,$by,$sid,$sname);",
                p =>
                {
                    p("$id", e.Id.ToString());
                    p("$o", i);
                    p("$ts", e.Timestamp.ToString(Iso));
                    p("$dir", (int)e.Direction);
                    p("$from", (object?)e.From ?? DBNull.Value);
                    p("$to", (object?)e.To ?? DBNull.Value);
                    p("$txt", e.Text);
                    p("$by", e.EnteredBy);
                    p("$sid", (object?)e.SectionId?.ToString() ?? DBNull.Value);
                    p("$sname", (object?)e.SectionName ?? DBNull.Value);
                });

            for (var j = 0; j < e.Edits.Count; j++)
            {
                var edit = e.Edits[j];
                Run(
                    inserts,
                    "INSERT INTO etb_entry_edits (id, entry_id, ordinal, previous_text, edited_by, edited_at, previous_from, previous_to) VALUES ($id,$eid,$o,$txt,$by,$at,$pfrom,$pto);",
                    p =>
                    {
                        p("$id", Guid.NewGuid().ToString());
                        p("$eid", e.Id.ToString());
                        p("$o", j);
                        p("$txt", edit.PreviousText);
                        p("$by", edit.EditedBy);
                        p("$at", edit.EditedAt.ToString(Iso));
                        p("$pfrom", (object?)edit.PreviousFrom ?? DBNull.Value);
                        p("$pto", (object?)edit.PreviousTo ?? DBNull.Value);
                    });
            }
        }
    }

    private static void WriteRoles(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Roles.Count; i++)
        {
            var r = incident.Roles[i];
            Run(
                inserts,
                "INSERT INTO role_assignments (id, ordinal, role, person_name, call_sign, from_time, to_time, section, phone, node_id, slot) VALUES ($id,$o,$role,$name,$cs,$from,$to,$sec,$ph,$node,$slot);",
                p =>
                {
                    p("$id", r.Id.ToString());
                    p("$o", i);
                    p("$role", r.Role);
                    p("$name", r.PersonName);
                    p("$cs", (object?)r.CallSign ?? DBNull.Value);
                    p("$from", (object?)r.From?.ToString(Iso) ?? DBNull.Value);
                    p("$to", (object?)r.To?.ToString(Iso) ?? DBNull.Value);
                    p("$sec", (object?)r.Section ?? DBNull.Value);
                    p("$ph", (object?)r.Phone ?? DBNull.Value);
                    p("$node", (object?)r.NodeId?.ToString() ?? DBNull.Value);
                    p("$slot", (object?)LeadershipKeys.SlotKey(r.Slot) ?? DBNull.Value);
                });
        }
    }

    private static void WriteForces(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Forces.Count; i++)
        {
            var f = incident.Forces[i];
            Run(
                inserts,
                "INSERT INTO force_units (id, ordinal, brigade, call_sign, personnel_count, scba_count, status, notes, officer_count, zugfuehrer_count, node_id, position_lat, position_lon, vehicle_type, label_dx, label_dy) VALUES ($id,$o,$b,$cs,$pc,$ac,$st,$n,$oc,$zc,$node,$lat,$lon,$vt,$ldx,$ldy);",
                p =>
                {
                    p("$id", f.Id.ToString());
                    p("$o", i);
                    p("$b", f.Brigade);
                    p("$cs", (object?)f.CallSign ?? DBNull.Value);
                    p("$pc", f.PersonnelCount);
                    p("$ac", f.ScbaCount);
                    p("$st", (object?)f.Status ?? DBNull.Value);
                    p("$n", (object?)f.Notes ?? DBNull.Value);
                    p("$oc", f.OfficerCount);
                    p("$zc", f.ZugfuehrerCount);
                    p("$node", (object?)f.NodeId?.ToString() ?? DBNull.Value);
                    p("$lat", (object?)f.Position?.Latitude ?? DBNull.Value);
                    p("$lon", (object?)f.Position?.Longitude ?? DBNull.Value);
                    p("$vt", (object?)f.VehicleType ?? DBNull.Value);
                    p("$ldx", (object?)f.LabelOffset?.Dx ?? DBNull.Value);
                    p("$ldy", (object?)f.LabelOffset?.Dy ?? DBNull.Value);
                });

            for (var j = 0; j < f.Edits.Count; j++)
            {
                var edit = f.Edits[j];
                Run(
                    inserts,
                    "INSERT INTO force_unit_edits (id, unit_id, ordinal, previous_officer_count, previous_personnel_count, previous_scba_count, edited_by, edited_at, previous_zugfuehrer_count) " + "VALUES ($id,$uid,$o,$poc,$ppc,$psc,$by,$at,$pzc);",
                    p =>
                    {
                        p("$id", Guid.NewGuid().ToString());
                        p("$uid", f.Id.ToString());
                        p("$o", j);
                        p("$poc", edit.PreviousOfficerCount);
                        p("$ppc", edit.PreviousPersonnelCount);
                        p("$psc", edit.PreviousScbaCount);
                        p("$by", edit.EditedBy);
                        p("$at", edit.EditedAt.ToString(Iso));
                        p("$pzc", edit.PreviousZugfuehrerCount);
                    });
            }
        }
    }

    private static void WriteScbaTrupps(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.ScbaTrupps.Count; i++)
        {
            var t = incident.ScbaTrupps[i];
            Run(
                inserts,
                "INSERT INTO scba_trupps (id, ordinal, trupp_number, designation, call_sign, task, registered_at, start_time, entry_pressure, withdraw_time, max_duration_minutes, return_pressure_bar, pressure_control_interval_minutes, exit_time, safety_trupp_id) " + "VALUES ($id,$o,$num,$des,$cs,$task,$reg,$start,$ep,$wd,$max,$ret,$interval,$exit,$safety);",
                p =>
                {
                    p("$id", t.Id.ToString());
                    p("$o", i);
                    p("$num", t.TruppNumber);
                    p("$des", t.Designation);
                    p("$cs", (object?)t.CallSign ?? DBNull.Value);
                    p("$task", (object?)t.Task ?? DBNull.Value);
                    p("$reg", t.RegisteredAt.ToString(Iso));
                    p("$start", (object?)t.StartTime?.ToString(Iso) ?? DBNull.Value);
                    p("$ep", (object?)t.EntryPressure ?? DBNull.Value);
                    p("$wd", (object?)t.WithdrawTime?.ToString(Iso) ?? DBNull.Value);
                    p("$max", t.MaxDurationMinutes);
                    p("$ret", t.ReturnPressureBar);
                    p("$interval", t.PressureControlIntervalMinutes);
                    p("$exit", (object?)t.ExitTime?.ToString(Iso) ?? DBNull.Value);
                    p("$safety", (object?)t.SafetyTruppId?.ToString() ?? DBNull.Value);
                });

            for (var j = 0; j < t.Members.Count; j++)
            {
                var member = t.Members[j];
                Run(
                    inserts,
                    "INSERT INTO scba_trupp_members (trupp_id, ordinal, role, name) VALUES ($tid,$o,$role,$name);",
                    p =>
                    {
                        p("$tid", t.Id.ToString());
                        p("$o", j);
                        p("$role", (int)member.Role);
                        p("$name", member.Name);
                    });
            }

            for (var j = 0; j < t.PressureReadings.Count; j++)
            {
                var reading = t.PressureReadings[j];
                Run(
                    inserts,
                    "INSERT INTO scba_pressure_readings (id, trupp_id, ordinal, reading_time, bar, location) VALUES ($id,$tid,$o,$time,$bar,$loc);",
                    p =>
                    {
                        p("$id", Guid.NewGuid().ToString());
                        p("$tid", t.Id.ToString());
                        p("$o", j);
                        p("$time", reading.Time.ToString(Iso));
                        p("$bar", reading.Bar);
                        p("$loc", (object?)reading.Location ?? DBNull.Value);
                    });
            }
        }
    }

    private static void WriteAudit(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Audit.Count; i++)
        {
            var a = incident.Audit[i];
            Run(
                inserts,
                "INSERT INTO audit_events (ordinal, at, action, by_operator) VALUES ($o,$at,$act,$by);",
                p =>
                {
                    p("$o", i);
                    p("$at", a.At.ToString(Iso));
                    p("$act", a.Action);
                    p("$by", a.By);
                });
        }
    }

    private static void WriteTimers(InsertCommands inserts, Incident incident)
    {
        foreach (var t in incident.Timers)
        {
            Run(
                inserts,
                "INSERT INTO incident_timers (key, cycle_anchor, interval_minutes, recurring_interval_minutes, is_running) VALUES ($k,$a,$i,$r,$run);",
                p =>
                {
                    p("$k", t.Key);
                    p("$a", t.CycleAnchor.ToString(Iso));
                    p("$i", t.IntervalMinutes);
                    p("$r", t.RecurringIntervalMinutes);
                    p("$run", t.IsRunning ? 1 : 0);
                });
        }
    }

    private static void WriteFiles(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Files.Count; i++)
        {
            var f = incident.Files[i];
            Run(
                inserts,
                "INSERT INTO incident_files (id, ordinal, file_name, content_type, size_bytes, added_at, added_by, display_name) VALUES ($id,$o,$fn,$ct,$sz,$at,$by,$dn);",
                p =>
                {
                    p("$id", f.Id.ToString());
                    p("$o", i);
                    p("$fn", f.FileName);
                    p("$ct", f.ContentType);
                    p("$sz", f.SizeBytes);
                    p("$at", f.AddedAt.ToString(Iso));
                    p("$by", f.AddedBy);
                    p("$dn", f.DisplayName);
                });
        }
    }

    private static void WriteMapOverlays(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.MapOverlays.Count; i++)
        {
            var o = incident.MapOverlays[i];
            Run(
                inserts,
                "INSERT INTO map_overlays (id, ordinal, file_id, name, imported_at, imported_by, frame_count, first_time, last_time, kind, west, south, east, north, attribution, hose_line) VALUES ($id,$o,$file,$name,$at,$by,$frames,$first,$last,$kind,$west,$south,$east,$north,$attr,$hose);",
                p =>
                {
                    p("$id", o.Id.ToString());
                    p("$o", i);
                    p("$file", o.FileId.ToString());
                    p("$name", o.Name);
                    p("$at", o.ImportedAt.ToString(Iso));
                    p("$by", o.ImportedBy);
                    p("$frames", o.FrameCount);
                    p("$first", (object?)o.FirstTime?.ToString(Iso) ?? DBNull.Value);
                    p("$last", (object?)o.LastTime?.ToString(Iso) ?? DBNull.Value);
                    p("$kind", (int)o.Kind);
                    p("$west", (object?)o.Bounds?.West ?? DBNull.Value);
                    p("$south", (object?)o.Bounds?.South ?? DBNull.Value);
                    p("$east", (object?)o.Bounds?.East ?? DBNull.Value);
                    p("$north", (object?)o.Bounds?.North ?? DBNull.Value);
                    p("$attr", (object?)o.Attribution ?? DBNull.Value);
                    p("$hose", (object?)HoseLineJson.Write(o.HoseLine) ?? DBNull.Value);
                });
        }
    }

    private static void WriteMapSketches(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.MapSketches.Count; i++)
        {
            var s = incident.MapSketches[i];
            Run(
                inserts,
                "INSERT INTO map_sketches (id, ordinal, sketch_key, name, label, is_area, points, drawn_at, drawn_by, is_planned, is_reversed, has_arrows) VALUES ($id,$o,$key,$name,$label,$area,$points,$at,$by,$planned,$reversed,$arrows);",
                p =>
                {
                    p("$id", s.Id.ToString());
                    p("$o", i);
                    p("$key", s.Key);
                    p("$name", s.Name);
                    p("$label", (object?)s.Label ?? DBNull.Value);
                    p("$area", s.IsArea ? 1 : 0);
                    p("$points", SketchPointsJson.Write(s.Points));
                    p("$at", s.DrawnAt.ToString(Iso));
                    p("$by", s.DrawnBy);
                    p("$planned", s.IsPlanned ? 1 : 0);
                    p("$reversed", s.IsReversed ? 1 : 0);
                    p("$arrows", s.HasArrows ? 1 : 0);
                });
        }
    }

    private static void WriteMapSigns(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.MapSigns.Count; i++)
        {
            var s = incident.MapSigns[i];
            Run(
                inserts,
                "INSERT INTO map_signs (id, ordinal, sign_key, name, position_lat, position_lon, placed_at, placed_by, is_suspected, is_acute, rotation) VALUES ($id,$o,$key,$name,$lat,$lon,$at,$by,$suspected,$acute,$rotation);",
                p =>
                {
                    p("$id", s.Id.ToString());
                    p("$o", i);
                    p("$key", s.Key);
                    p("$name", s.Name);
                    p("$lat", s.Position.Latitude);
                    p("$lon", s.Position.Longitude);
                    p("$at", s.PlacedAt.ToString(Iso));
                    p("$by", s.PlacedBy);
                    p("$suspected", s.IsSuspected ? 1 : 0);
                    p("$acute", s.IsAcute ? 1 : 0);
                    p("$rotation", s.Rotation);
                });
        }
    }

    private static void WriteCoBuildings(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Buildings.Count; i++)
        {
            var b = incident.Buildings[i];
            var descriptionsJson = System.Text.Json.JsonSerializer.Serialize(b.FloorDescriptions);
            var apartmentLabelsJson = System.Text.Json.JsonSerializer.Serialize(b.ApartmentLabels);
            var apartmentCountsJson = System.Text.Json.JsonSerializer.Serialize(b.ApartmentCounts);
            Run(
                inserts,
                "INSERT INTO co_buildings (id, name, floor_count, apartments_per_floor, floor_descriptions, ordinal, apartment_labels, underground_floor_count, apartment_counts) VALUES ($id,$name,$fc,$apf,$fd,$o,$al,$ufc,$ac);",
                p =>
                {
                    p("$id", b.Id.ToString());
                    p("$name", b.Name);
                    p("$fc", b.FloorCount);
                    p("$apf", b.ApartmentsPerFloor);
                    p("$fd", descriptionsJson);
                    p("$o", i);
                    p("$al", apartmentLabelsJson);
                    p("$ufc", b.UndergroundFloorCount);
                    p("$ac", apartmentCountsJson);
                });
        }
    }

    // The incident's own copy of its gases (#410), in display order. Decimals as invariant text.
    private static void WriteCoGases(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Gases.Count; i++)
        {
            var g = incident.Gases[i];
            Run(
                inserts,
                "INSERT INTO co_gases (id, ordinal, name, unit, direction, elevated, dangerous, lethal, plausible_up_to, upper_alarm) VALUES ($id,$o,$n,$u,$d,$e,$g,$l,$p,$a);",
                p =>
                {
                    p("$id", g.Id.ToString());
                    p("$o", i);
                    p("$n", g.Name);
                    p("$u", g.Unit);
                    p("$d", (int)g.Definition.Direction);
                    p("$e", (object?)GasDefinitionJson.ToText(g.Definition.Elevated) ?? DBNull.Value);
                    p("$g", (object?)GasDefinitionJson.ToText(g.Definition.Dangerous) ?? DBNull.Value);
                    p("$l", (object?)GasDefinitionJson.ToText(g.Definition.Lethal) ?? DBNull.Value);
                    p("$p", (object?)GasDefinitionJson.ToText(g.Definition.PlausibleUpTo) ?? DBNull.Value);
                    p("$a", (object?)GasDefinitionJson.ToText(g.Definition.UpperAlarm) ?? DBNull.Value);
                });
        }
    }

    private static void WriteCoDwellings(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Dwellings.Count; i++)
        {
            var d = incident.Dwellings[i];
            Run(
                inserts,
                "INSERT INTO co_dwellings (id, building_id, floor_ordinal, apartment_number, resident_name, status, key_available, gas_values, key_number) VALUES ($id,$bid,$fo,$an,$rn,$st,$kv,$gv,$kn);",
                p =>
                {
                    p("$id", d.Id.ToString());
                    p("$bid", d.BuildingId.ToString());
                    p("$fo", d.FloorOrdinal);
                    p("$an", d.ApartmentNumber);
                    p("$rn", (object?)d.ResidentName ?? DBNull.Value);
                    p("$st", (int)d.Status);
                    p("$kv", Domain.CoMeasurement.KeyAvailabilityEncoding.ToNullableBool(d.KeyAvailable) is { } k ? (k ? 1 : 0) : DBNull.Value);
                    p("$gv", System.Text.Json.JsonSerializer.Serialize(
                        d.Values.ToDictionary(kv => kv.Key.ToString(), kv => GasDefinitionJson.ToText(kv.Value))));
                    p("$kn", (object?)d.KeyNumber ?? DBNull.Value);
                });

            for (var j = 0; j < d.Readings.Count; j++)
            {
                var reading = d.Readings[j];
                Run(
                    inserts,
                    "INSERT INTO co_readings (id, dwelling_id, ordinal, measured_at, gas_id, measured_value, recorded_by) " + "VALUES ($id,$did,$o,$at,$g,$v,$by);",
                    p =>
                    {
                        p("$id", Guid.NewGuid().ToString());
                        p("$did", d.Id.ToString());
                        p("$o", j);
                        p("$at", reading.MeasuredAt.ToString(Iso));
                        p("$g", reading.GasId.ToString());
                        p("$v", (object?)GasDefinitionJson.ToText(reading.Value) ?? DBNull.Value);
                        p("$by", reading.RecordedBy);
                    });
            }
        }
    }

    private static void WriteTasks(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.Tasks.Count; i++)
        {
            var t = incident.Tasks[i];
            Run(
                inserts,
                "INSERT INTO incident_tasks (id, ordinal, text, assignee, importance, urgency, created_by, created_at, due_at, completed_at, completed_by, source_entry_id) " + "VALUES ($id,$o,$txt,$asg,$imp,$urg,$by,$cat,$due,$coat,$coby,$src);",
                p =>
                {
                    p("$id", t.Id.ToString());
                    p("$o", i);
                    p("$txt", t.Text);
                    p("$asg", t.Assignee);
                    p("$imp", (int)t.Importance);
                    p("$urg", (int)t.Urgency);
                    p("$by", t.CreatedBy);
                    p("$cat", t.CreatedAt.ToString(Iso));
                    p("$due", t.DueAt.ToString(Iso));
                    p("$coat", (object?)t.CompletedAt?.ToString(Iso) ?? DBNull.Value);
                    p("$coby", (object?)t.CompletedBy ?? DBNull.Value);
                    p("$src", (object?)t.SourceEntryId?.ToString() ?? DBNull.Value);
                });
        }
    }

    private static void WriteCommandNodes(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.CommandNodes.Count; i++)
        {
            var n = incident.CommandNodes[i];
            Run(
                inserts,
                "INSERT INTO command_nodes (id, ordinal, kind, name, parent_id, auftrag, standort, funkgruppe, rufname, telefon, dissolved_at, funkgruppen, fuehrungsfahrzeug, position_lat, position_lon, label_dx, label_dy) " + "VALUES ($id,$o,$kind,$name,$parent,$auftrag,$standort,$funk,$ruf,$tel,$dissolved,$funkgruppen,$fahrzeug,$lat,$lon,$ldx,$ldy);",
                p =>
                {
                    p("$id", n.Id.ToString());
                    p("$o", i);
                    p("$kind", LeadershipKeys.KindKey(n.Kind));
                    p("$name", n.Name);
                    p("$parent", (object?)n.ParentId?.ToString() ?? DBNull.Value);
                    p("$auftrag", (object?)n.Auftrag ?? DBNull.Value);
                    p("$standort", (object?)n.Standort ?? DBNull.Value);
                    p("$funk", (object?)n.Funkgruppe ?? DBNull.Value);
                    p("$ruf", (object?)n.Rufname ?? DBNull.Value);
                    p("$tel", (object?)n.Telefon ?? DBNull.Value);
                    p("$dissolved", (object?)n.DissolvedAt?.ToString(Iso) ?? DBNull.Value);
                    p("$funkgruppen", (object?)FunkgruppenJson.Write(n.Funkgruppen) ?? DBNull.Value);
                    p("$fahrzeug", (object?)n.Fuehrungsfahrzeug ?? DBNull.Value);
                    p("$lat", (object?)n.Position?.Latitude ?? DBNull.Value);
                    p("$lon", (object?)n.Position?.Longitude ?? DBNull.Value);
                    p("$ldx", (object?)n.LabelOffset?.Dx ?? DBNull.Value);
                    p("$ldy", (object?)n.LabelOffset?.Dy ?? DBNull.Value);
                });
        }
    }

    private static void WriteInvolvedParties(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.InvolvedParties.Count; i++)
        {
            var party = incident.InvolvedParties[i];
            Run(
                inserts,
                "INSERT INTO involved_parties (id, ordinal, name, phone, notes, created_by, created_at, dwelling_id, dwelling_label, whereabouts, whereabouts_at) " + "VALUES ($id,$o,$name,$phone,$notes,$by,$cat,$dwelling,$dwellingLabel,$where,$whereAt);",
                p =>
                {
                    p("$id", party.Id.ToString());
                    p("$o", i);
                    p("$name", party.Name);
                    p("$phone", (object?)party.Phone ?? DBNull.Value);
                    p("$notes", (object?)party.Notes ?? DBNull.Value);
                    p("$by", party.CreatedBy);
                    p("$cat", party.CreatedAt.ToString(Iso));
                    p("$dwelling", (object?)party.DwellingId?.ToString() ?? DBNull.Value);
                    p("$dwellingLabel", (object?)party.DwellingLabel ?? DBNull.Value);
                    p("$where", (object?)party.Whereabouts ?? DBNull.Value);
                    p("$whereAt", (object?)party.WhereaboutsAt?.ToString(Iso) ?? DBNull.Value);
                });
        }
    }

    private static void WriteIssuedItems(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.IssuedItems.Count; i++)
        {
            var item = incident.IssuedItems[i];
            Run(
                inserts,
                "INSERT INTO issued_items (id, ordinal, device, issued_to, issued_to_phone, issued_to_details, remark, issued_by, issued_at, returned_at, returned_by) VALUES ($id,$o,$dev,$to,$phone,$details,$remark,$by,$at,$rat,$rby);",
                p =>
                {
                    p("$id", item.Id.ToString());
                    p("$o", i);
                    p("$dev", item.Device);
                    p("$to", item.IssuedTo);
                    p("$phone", (object?)item.IssuedToPhone ?? DBNull.Value);
                    p("$details", (object?)item.IssuedToDetails ?? DBNull.Value);
                    p("$remark", (object?)item.Remark ?? DBNull.Value);
                    p("$by", item.IssuedBy);
                    p("$at", item.IssuedAt.ToString(Iso));
                    p("$rat", (object?)item.ReturnedAt?.ToString(Iso) ?? DBNull.Value);
                    p("$rby", (object?)item.ReturnedBy ?? DBNull.Value);
                });
        }
    }

    private static void WriteSituationReports(InsertCommands inserts, Incident incident)
    {
        for (var i = 0; i < incident.SituationReports.Count; i++)
        {
            var report = incident.SituationReports[i];
            Run(
                inserts,
                "INSERT INTO situation_reports (id, ordinal, number, reporter, location, situation, measures, units, requests, created_by, created_at, sent_at, sent_by, etb_entry_id) VALUES ($id,$o,$nr,$rep,$loc,$sit,$mea,$uni,$req,$by,$cat,$sat,$sby,$eid);",
                p =>
                {
                    p("$id", report.Id.ToString());
                    p("$o", i);
                    p("$nr", (object?)report.Number ?? DBNull.Value);
                    p("$rep", (object?)report.Reporter ?? DBNull.Value);
                    p("$loc", (object?)report.Location ?? DBNull.Value);
                    p("$sit", (object?)report.Situation ?? DBNull.Value);
                    p("$mea", (object?)report.Measures ?? DBNull.Value);
                    p("$uni", (object?)report.Units ?? DBNull.Value);
                    p("$req", (object?)report.Requests ?? DBNull.Value);
                    p("$by", report.CreatedBy);
                    p("$cat", report.CreatedAt.ToString(Iso));
                    p("$sat", (object?)report.SentAt?.ToString(Iso) ?? DBNull.Value);
                    p("$sby", (object?)report.SentBy ?? DBNull.Value);
                    p("$eid", (object?)report.EtbEntryId?.ToString() ?? DBNull.Value);
                });
        }
    }

    private static void WriteChecklist(InsertCommands inserts, Domain.ChecklistList list, int ordinal)
    {
        Run(
            inserts,
            "INSERT INTO checklist_lists (id, ordinal, title) VALUES ($id,$o,$t);",
            p =>
            {
                p("$id", list.Id.ToString());
                p("$o", ordinal);
                p("$t", list.Title);
            });

        for (var i = 0; i < list.Items.Count; i++)
        {
            var c = list.Items[i];
            Run(
                inserts,
                "INSERT INTO checklist_items (id, ordinal, text, is_done, note, is_mandatory, kind, list_id) VALUES ($id,$o,$t,$d,$n,$m,$k,$l);",
                p =>
                {
                    p("$id", c.Id.ToString());
                    p("$o", i);
                    p("$t", c.Text);
                    p("$d", c.IsDone ? 1 : 0);
                    p("$n", (object?)c.Note ?? DBNull.Value);
                    p("$m", c.IsMandatory ? 1 : 0);

                    // kind is retired: list_id names the list now. The column is kept (dormant)
                    // so the schema is unchanged, the same call ils_number made; always written 0.
                    p("$k", 0);
                    p("$l", list.Id.ToString());
                });
        }
    }

    /// <summary>
    /// Reads only the incident's lifecycle state, read-only and without migrating the file — meant
    /// for the Home overview's closed marker, which must not mutate files just to display them.
    /// `state` lives in the base schema's <c>incident_meta</c>, so this works across schema versions;
    /// any failure (missing, corrupt, locked, too new) returns null so the overview degrades quietly.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1031",
        Justification = "Intentional: any failure (missing, corrupt, locked, or schema too new) must return null so the overview degrades quietly, per TryReadState's contract.")]
    public static IncidentState? TryReadState(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var cn = SqliteConnectionFactory.OpenReadOnly(path);
            using var cmd = cn.CreateCommand();
            cmd.CommandText = "SELECT state FROM incident_meta LIMIT 1;";
            var raw = cmd.ExecuteScalar();
            return raw is null ? null : (IncidentState)Convert.ToInt32(raw, CultureInfo.InvariantCulture);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The Einsatz alone, for a caller with nobody to tell about damage.</summary>
    public static Incident Load(string path) => LoadWithDamage(path).Incident;

    /// <summary>
    /// Reads an Einsatz with everything in it that can be read (#1106). A damaged date or id never
    /// keeps the file from opening: the row stays, and what was unreadable is reported.
    /// </summary>
    public static LoadedIncident LoadWithDamage(string path)
    {
        // Check before opening: SQLite would otherwise report a missing file as a bare "unable to
        // open database file", and the caller cannot tell that apart from a corrupt one.
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Die Datei wurde nicht gefunden.", path);
        }

        // Bring an older file up to the current schema before reading it. A file last written
        // by an earlier version sits at its old schema_version; without this, Load would query
        // tables that don't exist yet. Migration is version-gated/idempotent and only adds empty
        // tables or empty columns, so re-opening a closed incident read-only afterwards still reads
        // no new content. The version gate alone is not enough -- a build from a parallel branch can
        // stamp a marker whose meaning differs from this lineage's, so Migrate also reconciles the
        // file's real columns against the expected schema on every open (see SchemaGuard).
        using (var migrateCn = SqliteConnectionFactory.OpenExisting(path))
        {
            Migrations.Migrate(migrateCn);
            LegacyAttachmentFolder.Import(migrateCn, path);
            IncidentFileBlobs.DeleteDetached(migrateCn);
        }

        MigratedPaths[Path.GetFullPath(path)] = 0;

        // Peek at state with a read-only connection to decide open mode.
        IncidentState state;
        using (var probe = SqliteConnectionFactory.OpenReadOnly(path))
        using (var cmd = probe.CreateCommand())
        {
            cmd.CommandText = "SELECT state FROM incident_meta LIMIT 1;";
            var raw = cmd.ExecuteScalar() ?? throw new InvalidOperationException("No incident in file.");
            state = (IncidentState)Convert.ToInt32(raw, CultureInfo.InvariantCulture);
        }

        using var cn = state == IncidentState.Closed
            ? SqliteConnectionFactory.OpenReadOnly(path)
            : SqliteConnectionFactory.OpenExisting(path);

        var meta = ReadRow(
            cn,
            "SELECT id, started_at, state, incident_number, ils_number, keyword, street, district, status, closed_at, closed_by, house_number, postal_code, place, el_standort, el_rufname, el_telefon, el_funkgruppen, location_lat, location_lon, nav_overrides, el_fuehrungsfahrzeug, dispatch_channel, lagefuehrung_node_id FROM incident_meta LIMIT 1;");

        var log = new DamageLog();
        var einsatz = log.In("Einsatzdaten");

        // One query per table, grouped in C# -- the same shape as editsByEntry below. Items whose
        // list_id matches no list row are left out and reported: V23 fills list_id for every row it
        // finds, so a null here means a row SchemaGuard repaired the column for after the fact, and
        // filing it under a list it was never part of would be a guess.
        var checkliste = log.In("Checkliste");
        var checklistItemsByList = ReadAll(
            cn,
            "SELECT list_id, id, text, is_done, note, is_mandatory FROM checklist_items ORDER BY ordinal;",
            r => (ListId: checkliste.Key(Str(r, 0)),
                  Item: Domain.ChecklistItem.Rehydrate(checkliste.Id(Str(r, 1)), r.GetString(2), r.GetInt32(3) != 0, Str(r, 4), r.GetInt32(5) != 0)))
            .GroupBy(x => x.ListId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Item).ToList());

        var checklists = ReadAll(
            cn,
            "SELECT id, title FROM checklist_lists ORDER BY ordinal;",
            r => (Id: checkliste.Id(Str(r, 0)), Title: r.GetString(1)))
            .Select(l => Domain.ChecklistList.Rehydrate(l.Id, l.Title, ItemsOf(l.Id)))
            .ToList();

        IReadOnlyList<Domain.ChecklistItem> ItemsOf(Guid listId) =>
            checklistItemsByList.TryGetValue(listId, out var items)
                ? items
                : Array.Empty<Domain.ChecklistItem>();

        checkliste.Unplaced(CountWithout(checklistItemsByList, checklists.Select(l => l.Id)));

        var etb = log.In("ETB");
        var editsByEntry = ReadAll(
            cn,
            "SELECT entry_id, previous_text, edited_by, edited_at, previous_from, previous_to FROM etb_entry_edits ORDER BY ordinal;",
            r => (EntryId: etb.Key(Str(r, 0)),
                  Edit: new Domain.Etb.EtbEntryEdit(r.GetString(1), r.GetString(2), etb.Date(Str(r, 3)), Str(r, 4), Str(r, 5))))
            .GroupBy(x => x.EntryId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Edit).ToList());

        var journal = ReadAll(
            cn,
            "SELECT id, timestamp, direction, from_party, to_party, text, entered_by, section_id, section_name FROM etb_entries ORDER BY ordinal;",
            r =>
            {
                var id = etb.Id(Str(r, 0));
                return Domain.Etb.EtbEntry.Rehydrate(
                    id,
                    etb.Date(Str(r, 1)),
                    (Domain.Etb.EtbDirection)r.GetInt32(2),
                    r.GetString(5),
                    r.GetString(6),
                    Str(r, 3),
                    Str(r, 4),
                    editsByEntry.TryGetValue(id, out var eds) ? eds : null,
                    etb.Reference(Str(r, 7)),
                    Str(r, 8));
            });

        etb.Unplaced(CountWithout(editsByEntry, journal.Select(e => e.Id)));

        var funktionen = log.In("Funktionen");
        var roles = ReadAll(
            cn,
            "SELECT id, role, person_name, call_sign, from_time, to_time, section, phone, node_id, slot FROM role_assignments ORDER BY ordinal;",
            r => new Domain.RoleAssignment(
                funktionen.Id(Str(r, 0)),
                r.GetString(1),
                r.GetString(2),
                Str(r, 3),
                funktionen.NullableDate(Str(r, 4)),
                funktionen.NullableDate(Str(r, 5)),
                Str(r, 6),
                Str(r, 7),
                funktionen.Reference(Str(r, 8)),
                LeadershipKeys.SlotFrom(Str(r, 9))));

        var kraefte = log.In("Kräfte");
        var strengthEditsByUnit = ReadAll(
            cn,
            "SELECT unit_id, previous_officer_count, previous_personnel_count, previous_scba_count, edited_by, edited_at, previous_zugfuehrer_count FROM force_unit_edits ORDER BY ordinal;",
            r => (UnitId: kraefte.Key(Str(r, 0)),
                  Edit: new Domain.ForceUnitStrengthEdit(r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetString(4), kraefte.Date(Str(r, 5)), r.GetInt32(6))))
            .GroupBy(x => x.UnitId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Edit).ToList());

        var forces = ReadAll(
            cn,
            "SELECT id, brigade, call_sign, personnel_count, scba_count, status, notes, officer_count, zugfuehrer_count, node_id, position_lat, position_lon, vehicle_type, label_dx, label_dy FROM force_units ORDER BY ordinal;",
            r => Domain.ForceUnit.Rehydrate(
                kraefte.Id(Str(r, 0)),
                r.GetString(1),
                Str(r, 2),
                r.GetInt32(3),
                r.GetInt32(4),
                Str(r, 5),
                Str(r, 6),
                r.GetInt32(7),
                strengthEditsByUnit.TryGetValue(kraefte.Key(Str(r, 0)), out var eds) ? eds : null,
                r.GetInt32(8),
                kraefte.Reference(Str(r, 9)),
                Domain.ValueObjects.GeoPoint.TryCreate(NullableDouble(r, 10), NullableDouble(r, 11)),
                Domain.VehicleTypes.FromStored(Str(r, 12)),
                Domain.ValueObjects.LabelOffset.TryCreate(NullableDouble(r, 13), NullableDouble(r, 14))));

        kraefte.Unplaced(CountWithout(strengthEditsByUnit, forces.Select(f => f.Id)));

        var atemschutz = log.In("Atemschutz");
        var membersByTrupp = ReadAll(
            cn,
            "SELECT trupp_id, role, name FROM scba_trupp_members ORDER BY ordinal;",
            r => (TruppId: atemschutz.Key(Str(r, 0)),
                  Member: new Domain.Atemschutz.TruppMember(
                      (Domain.Atemschutz.TruppRole)r.GetInt32(1), r.GetString(2))))
            .GroupBy(x => x.TruppId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Member).ToList());

        var readingsByTrupp = ReadAll(
            cn,
            "SELECT trupp_id, reading_time, bar, location FROM scba_pressure_readings ORDER BY ordinal;",
            r => (TruppId: atemschutz.Key(Str(r, 0)),
                  Reading: new Domain.Atemschutz.PressureReading(atemschutz.Date(Str(r, 1)), r.GetInt32(2), Str(r, 3))))
            .GroupBy(x => x.TruppId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Reading).ToList());

        var scbaTrupps = ReadAll(
            cn,
            "SELECT id, trupp_number, designation, call_sign, task, registered_at, start_time, withdraw_time, entry_pressure, max_duration_minutes, return_pressure_bar, pressure_control_interval_minutes, exit_time, safety_trupp_id FROM scba_trupps ORDER BY ordinal;",
            r =>
            {
                var id = atemschutz.Id(Str(r, 0));
                return Domain.Atemschutz.AtemschutzTrupp.Rehydrate(
                    id,
                    r.GetInt32(1),
                    atemschutz.Date(Str(r, 5)),
                    atemschutz.NullableDate(Str(r, 6)),
                    atemschutz.NullableDate(Str(r, 7)),
                    r.GetString(2),
                    membersByTrupp.TryGetValue(id, out var ms) ? ms : Enumerable.Empty<Domain.Atemschutz.TruppMember>(),
                    Str(r, 3),
                    Str(r, 4),
                    NullableInt(r, 8),
                    r.GetInt32(9),
                    r.GetInt32(10),
                    r.GetInt32(11),
                    atemschutz.NullableDate(Str(r, 12)),
                    readingsByTrupp.TryGetValue(id, out var rs) ? rs : Enumerable.Empty<Domain.Atemschutz.PressureReading>(),
                    atemschutz.Reference(Str(r, 13)));
            });

        var truppIds = scbaTrupps.Select(t => t.Id).ToList();
        atemschutz.Unplaced(CountWithout(membersByTrupp, truppIds) + CountWithout(readingsByTrupp, truppIds));

        var protokoll = log.In("Protokoll");
        var audit = ReadAll(
            cn,
            "SELECT at, action, by_operator FROM audit_events ORDER BY ordinal;",
            r => new Domain.AuditEvent(protokoll.Date(Str(r, 0)), r.GetString(1), r.GetString(2)));

        var erinnerungen = log.In("Erinnerungen");
        var timers = ReadAll(
            cn,
            "SELECT key, cycle_anchor, interval_minutes, recurring_interval_minutes, is_running FROM incident_timers;",
            r => new Domain.Time.IncidentTimerState(
                r.GetString(0), erinnerungen.Date(Str(r, 1)), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4) != 0));

        // display_name is null on rows written before this column existed -- fall back to
        // file_name, same idiom as the Einsatznummer legacy fallback just below.
        var dateien = log.In("Dateien");
        var files = ReadAll(
            cn,
            "SELECT id, file_name, content_type, size_bytes, added_at, added_by, display_name FROM incident_files ORDER BY ordinal;",
            r => Domain.Files.IncidentFile.Rehydrate(
                dateien.FileId(Str(r, 0)),
                r.GetString(1),
                Str(r, 6) ?? r.GetString(1),
                r.GetString(2),
                r.GetInt64(3),
                dateien.Date(Str(r, 4)),
                r.GetString(5)));

        var gasmessung = log.In("Gasmessung");
        var buildings = ReadAll(
            cn,
            "SELECT id, name, floor_count, apartments_per_floor, floor_descriptions, ordinal, apartment_labels, underground_floor_count, apartment_counts FROM co_buildings ORDER BY ordinal;",
            r =>
            {
                var fdJson = r.GetString(4);
                var fd = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string?>>(fdJson)
                         ?? new Dictionary<string, string?>();
                var fdDict = fd.ToDictionary(
                    kv => int.Parse(kv.Key, CultureInfo.InvariantCulture),
                    kv => kv.Value);

                // apartment_labels is null on rows written before this column existed.
                var alJson = Str(r, 6);
                var alDict = alJson is null
                    ? new Dictionary<string, string?>()
                    : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string?>>(alJson)
                        ?? new Dictionary<string, string?>();

                // apartment_counts is null on rows written before this column existed (#265).
                var acJson = Str(r, 8);
                var acDict = acJson is null
                    ? new Dictionary<int, int>()
                    : (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(acJson)
                        ?? new Dictionary<string, int>())
                        .ToDictionary(kv => int.Parse(kv.Key, CultureInfo.InvariantCulture), kv => kv.Value);

                return Domain.CoMeasurement.Building.Rehydrate(
                    gasmessung.Id(Str(r, 0)),
                    r.GetString(1),
                    r.GetInt32(2),
                    r.GetInt32(3),
                    fdDict,
                    r.GetInt32(5),
                    alDict,
                    r.GetInt32(7),
                    acDict);
            });

        // Grouped up front rather than queried per Wohnung, the same shape as strengthEditsByUnit
        // above. Ordered by dwelling_id as well as ordinal: grouping alone would survive a bare
        // "ORDER BY ordinal", but the series' order is the whole point of storing it.
        // A reading whose gas id does not parse is dropped here; one naming a gas the list lacks is
        // dropped by Incident.Rehydrate, which applies the same rule to a sync snapshot.
        var readings = ReadAll(
            cn,
            "SELECT dwelling_id, measured_at, gas_id, measured_value, recorded_by FROM co_readings ORDER BY dwelling_id, ordinal;",
            r => (DwellingId: gasmessung.Key(Str(r, 0)),
                  NamesGas: !r.IsDBNull(2),
                  GasId: gasmessung.Reference(Str(r, 2)),
                  MeasuredAt: gasmessung.Date(Str(r, 1)),
                  Value: GasDefinitionJson.FromText(Str(r, 3)),
                  RecordedBy: r.GetString(4)));
        gasmessung.Unplaced(readings.Count(x => !x.NamesGas));
        var readingsByDwelling = readings
            .Where(x => x.GasId is not null)
            .GroupBy(x => x.DwellingId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => new Domain.CoMeasurement.CoReading(x.MeasuredAt, x.GasId.GetValueOrDefault(), x.Value, x.RecordedBy)).ToList());

        var gases = ReadAll(
            cn,
            "SELECT id, name, unit, direction, elevated, dangerous, lethal, plausible_up_to, upper_alarm FROM co_gases ORDER BY ordinal;",
            r => new Domain.CoMeasurement.IncidentGas(
                gasmessung.Id(Str(r, 0)),
                new Domain.CoMeasurement.GasDefinition(
                    r.GetString(1),
                    r.GetString(2),
                    (Domain.CoMeasurement.GasDirection)r.GetInt32(3),
                    GasDefinitionJson.FromText(Str(r, 4)),
                    GasDefinitionJson.FromText(Str(r, 5)),
                    GasDefinitionJson.FromText(Str(r, 6)),
                    GasDefinitionJson.FromText(Str(r, 7)),
                    GasDefinitionJson.FromText(Str(r, 8)))));

        var dwellings = ReadAll(
            cn,
            "SELECT id, building_id, floor_ordinal, apartment_number, resident_name, status, key_available, gas_values, key_number FROM co_dwellings ORDER BY floor_ordinal, apartment_number;",
            r =>
            {
                var id = gasmessung.Id(Str(r, 0));
                return Domain.CoMeasurement.Dwelling.Rehydrate(
                    id,
                    gasmessung.Id(Str(r, 1)),
                    r.GetInt32(2),
                    r.GetInt32(3),
                    Str(r, 4),
                    (Domain.CoMeasurement.DwellingStatus)r.GetInt32(5),
                    Domain.CoMeasurement.KeyAvailabilityEncoding.FromNullableBool(r.IsDBNull(6) ? null : r.GetInt32(6) == 1),
                    GasValues(r.GetString(7), gasmessung),
                    readingsByDwelling.TryGetValue(id, out var rs) ? rs : null,
                    Str(r, 8));
            });

        gasmessung.Unplaced(CountWithout(readingsByDwelling, dwellings.Select(d => d.Id)));
        var buildingIds = buildings.Select(b => b.Id).ToHashSet();
        gasmessung.Hidden(dwellings.Count(d => !buildingIds.Contains(d.BuildingId)));

        var aufgaben = log.In("Aufgaben");
        var tasks = ReadAll(
            cn,
            "SELECT id, text, assignee, importance, urgency, created_by, created_at, due_at, completed_at, completed_by, source_entry_id FROM incident_tasks ORDER BY ordinal;",
            r => Domain.Tasks.IncidentTask.Rehydrate(
                aufgaben.Id(Str(r, 0)),
                aufgaben.Date(Str(r, 6)),
                r.GetString(1),
                r.GetString(2),
                (Domain.Tasks.TaskImportance)r.GetInt32(3),
                (Domain.Tasks.TaskUrgency)r.GetInt32(4),
                r.GetString(5),
                aufgaben.DueDate(Str(r, 7)),
                aufgaben.NullableDate(Str(r, 8)),
                Str(r, 9),
                aufgaben.Reference(Str(r, 10))));

        var beteiligte = log.In("Beteiligte");
        var involvedParties = ReadAll(
            cn,
            "SELECT id, name, phone, notes, created_by, created_at, dwelling_id, dwelling_label, whereabouts, whereabouts_at FROM involved_parties ORDER BY ordinal;",
            r => Domain.Involved.InvolvedParty.Rehydrate(
                beteiligte.Id(Str(r, 0)),
                r.GetString(1),
                Str(r, 2),
                Str(r, 3),
                r.GetString(4),
                beteiligte.Date(Str(r, 5)),
                beteiligte.Reference(Str(r, 6)),
                Str(r, 7),
                Str(r, 8),
                beteiligte.NullableDate(Str(r, 9))));

        var lagemeldungen = log.In("Lagemeldungen");
        var situationReports = ReadAll(
            cn,
            "SELECT id, number, reporter, location, situation, measures, units, requests, created_by, created_at, sent_at, sent_by, etb_entry_id FROM situation_reports ORDER BY ordinal;",
            r => Domain.SituationReports.SituationReport.Rehydrate(
                lagemeldungen.Id(Str(r, 0)),
                NullableInt(r, 1),
                Str(r, 2),
                Str(r, 3),
                Str(r, 4),
                Str(r, 5),
                Str(r, 6),
                Str(r, 7),
                r.GetString(8),
                lagemeldungen.Date(Str(r, 9)),
                lagemeldungen.NullableDate(Str(r, 10)),
                Str(r, 11),
                lagemeldungen.Reference(Str(r, 12))));

        var ausgabe = log.In("Ausgabe");
        var issuedItems = ReadAll(
            cn,
            "SELECT id, device, issued_to, issued_to_phone, issued_to_details, remark, issued_by, issued_at, returned_at, returned_by FROM issued_items ORDER BY ordinal;",
            r => Domain.Equipment.IssuedItem.Rehydrate(
                ausgabe.Id(Str(r, 0)),
                r.GetString(1),
                r.GetString(2),
                Str(r, 3),
                Str(r, 4),
                Str(r, 5),
                ausgabe.Date(Str(r, 7)),
                r.GetString(6),
                ausgabe.NullableDate(Str(r, 8)),
                Str(r, 9)));

        var fuehrung = log.In("Führung");
        var commandNodes = ReadAll(
            cn,
            "SELECT id, kind, name, parent_id, auftrag, standort, funkgruppe, rufname, telefon, dissolved_at, funkgruppen, fuehrungsfahrzeug, position_lat, position_lon, label_dx, label_dy FROM command_nodes ORDER BY ordinal;",
            r => Domain.Leadership.CommandNode.Rehydrate(
                fuehrung.Id(Str(r, 0)),
                LeadershipKeys.KindFrom(Str(r, 1)),
                r.GetString(2),
                fuehrung.Reference(Str(r, 3)),
                Str(r, 4),
                Str(r, 5),
                Str(r, 6),
                Str(r, 7),
                Str(r, 8),
                fuehrung.NullableDate(Str(r, 9)),
                FunkgruppenJson.Read(Str(r, 10)),
                Str(r, 11),
                Domain.ValueObjects.GeoPoint.TryCreate(NullableDouble(r, 12), NullableDouble(r, 13)),
                Domain.ValueObjects.LabelOffset.TryCreate(NullableDouble(r, 14), NullableDouble(r, 15))));

        var lagekarte = log.In("Lagekarte");

        // An Ebene whose file cannot be named has nothing to show, so it is left out and reported. A
        // forecast time that does not read counts as none: the Ebene is then shown without its hours.
        var mapOverlays = ReadAll(
            cn,
            "SELECT id, file_id, name, imported_at, imported_by, frame_count, first_time, last_time, kind, west, south, east, north, attribution, hose_line FROM map_overlays ORDER BY ordinal;",
            r => Guid.TryParse(Str(r, 1), out var fileId)
                ? Domain.Map.MapOverlay.Rehydrate(
                    lagekarte.Id(Str(r, 0)),
                    fileId,
                    Str(r, 2),
                    lagekarte.Date(Str(r, 3)),
                    Str(r, 4),
                    NullableInt(r, 5) ?? 1,
                    ReadableOrNone(lagekarte.NullableDate(Str(r, 6))),
                    ReadableOrNone(lagekarte.NullableDate(Str(r, 7))),
                    (Domain.Map.MapOverlayKind)(NullableInt(r, 8) ?? 0),
                    Domain.ValueObjects.GeoBox.TryCreate(NullableDouble(r, 9), NullableDouble(r, 10), NullableDouble(r, 11), NullableDouble(r, 12)),
                    Str(r, 13),
                    HoseLineJson.Read(Str(r, 14)))
                : null);
        lagekarte.Unplaced(mapOverlays.Count(x => x is null));

        // Likewise a sign whose place does not read.
        var mapSigns = ReadAll(
            cn,
            "SELECT id, sign_key, name, position_lat, position_lon, placed_at, placed_by, is_suspected, is_acute, rotation FROM map_signs ORDER BY ordinal;",
            r => Domain.ValueObjects.GeoPoint.TryCreate(NullableDouble(r, 3), NullableDouble(r, 4)) is { } position
                ? Domain.Map.MapSign.Rehydrate(
                    lagekarte.Id(Str(r, 0)),
                    Str(r, 1),
                    Str(r, 2),
                    position,
                    lagekarte.Date(Str(r, 5)),
                    Str(r, 6),
                    (NullableInt(r, 7) ?? 0) != 0,
                    (NullableInt(r, 8) ?? 0) != 0,
                    NullableInt(r, 9) ?? 0)
                : null);
        lagekarte.Unplaced(mapSigns.Count(x => x is null));

        // Likewise a line or area with too few points left.
        var mapSketches = ReadAll(
            cn,
            "SELECT id, sketch_key, name, label, is_area, points, drawn_at, drawn_by, is_planned, is_reversed, has_arrows FROM map_sketches ORDER BY ordinal;",
            r => Domain.Map.MapSketch.Rehydrate(
                lagekarte.Id(Str(r, 0)),
                Str(r, 1),
                Str(r, 2),
                Str(r, 3),
                (NullableInt(r, 4) ?? 0) != 0,
                SketchPointsJson.Read(Str(r, 5)),
                lagekarte.Date(Str(r, 6)),
                Str(r, 7),
                (NullableInt(r, 8) ?? 0) != 0,
                (NullableInt(r, 9) ?? 0) != 0,
                (NullableInt(r, 10) ?? 0) != 0));
        lagekarte.Unplaced(mapSketches.Count(x => x is null));

        // Legacy fallback: files written before the Einsatznummer unification carry the 4-digit
        // number in ils_number and nothing in incident_number. Load that old value as the
        // Einsatznummer so pre-existing incidents keep their number.
        var incidentNumber =
            meta[3] is string n ? new Domain.ValueObjects.IncidentNumber(n)
            : meta[4] is string legacyIls ? new Domain.ValueObjects.IncidentNumber(legacyIls)
            : null;

        var incident = Incident.Rehydrate(
            einsatz.Id(meta[0] as string),
            einsatz.Date(meta[1] as string),
            (IncidentState)Convert.ToInt32(meta[2], CultureInfo.InvariantCulture),
            incidentNumber,
            meta[5] as string,
            meta[6] as string,
            meta[7] as string,
            meta[8] as string,
            einsatz.NullableDate(StoredText(meta[9])),
            meta[10] as string,
            checklists,
            journal,
            roles,
            forces,
            scbaTrupps,
            audit,
            timers,
            files,
            tasks,
            buildings,
            dwellings,
            involvedParties,
            meta[11] as string,
            meta[12] as string,
            meta[13] as string,
            situationReports,
            issuedItems,
            commandNodes,
            new Domain.Leadership.LeadershipPost(
                meta[14] as string, meta[15] as string, meta[16] as string, FunkgruppenJson.Read(meta[17] as string), meta[21] as string),
            Domain.ValueObjects.GeoPoint.TryCreate(Real(meta[18]), Real(meta[19])),
            NavOverridesJson.Read(meta[20] as string),
            mapOverlays.OfType<Domain.Map.MapOverlay>(),
            gases,
            meta[22] as string,
            einsatz.Reference(StoredText(meta[23])),
            mapSigns.OfType<Domain.Map.MapSign>(),
            mapSketches.OfType<Domain.Map.MapSketch>());

        // Rehydrate drops what was measured of a gas the list lacks, which is all of it once that
        // gas's own id was unreadable.
        var gasIds = incident.Gases.Select(g => g.Id).ToHashSet();
        gasmessung.Unplaced(dwellings.Sum(d => MeasuredWithoutGas(d, gasIds)));
        return new LoadedIncident(incident, log.ToDamage());
    }

    /// <summary>
    /// Writes the Einsatzdatei as it is now to a new file beside it, "… (beschädigt).lagebuch", and
    /// returns that path. For a damaged file about to be edited: a save rewrites every table, so
    /// what could not be read would be gone for good (#1106). Never overwrites a file, and leaves
    /// none behind when it fails.
    /// </summary>
    public static string KeepDamagedCopy(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var copy = ReserveCopy(Path.GetFullPath(path));
        try
        {
            // SQLite's own backup rather than a file copy: pages still in the -wal belong to it.
            using var source = SqliteConnectionFactory.OpenReadOnly(path);
            using var target = SqliteConnectionFactory.OpenForBackup(copy);
            source.BackupDatabase(target);
        }
        catch
        {
            File.Delete(copy);
            throw;
        }

        return copy;
    }

    // Creates the file, so that the name is taken before anything is written to it.
    private static string ReserveCopy(string fullPath)
    {
        var folder = Path.GetDirectoryName(fullPath);
        var name = Path.GetFileNameWithoutExtension(fullPath);
        var extension = Path.GetExtension(fullPath);
        for (var i = 1; ; i++)
        {
            var suffix = i == 1 ? " (beschädigt)" : string.Create(CultureInfo.InvariantCulture, $" (beschädigt {i})");
            var candidate = Path.Join(folder, name + suffix + extension);
            if (File.Exists(candidate))
            {
                continue;
            }

            using var reserved = new FileStream(candidate, FileMode.CreateNew);
            return candidate;
        }
    }

    // Children whose parent is not in the file. They cannot be shown anywhere, so they are left out.
    private static int CountWithout<T>(Dictionary<Guid, List<T>> childrenByParent, IEnumerable<Guid> parents)
    {
        var known = parents.ToHashSet();
        return childrenByParent.Where(g => !known.Contains(g.Key)).Sum(g => g.Value.Count);
    }

    // A current value is the last reading of its gas, so it counts only where there is no reading.
    private static int MeasuredWithoutGas(Domain.CoMeasurement.Dwelling dwelling, HashSet<Guid> gasIds)
    {
        var readings = dwelling.Readings.Where(r => !gasIds.Contains(r.GasId)).ToList();
        return readings.Count
            + dwelling.Values.Keys.Count(id => !gasIds.Contains(id) && !readings.Exists(r => r.GasId == id));
    }

    // SQLite keeps a BLOB in a TEXT column. That is a value nobody can read, not a missing one.
    private static string? StoredText(object? value) => value is null ? null : value as string ?? string.Empty;

    private static DateTimeOffset? ReadableOrNone(DateTimeOffset? time) =>
        time is { } t && Domain.Time.UnreadableTime.IsUnreadable(t) ? null : time;

    private static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private static int? NullableInt(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);

    // A coordinate is only taken as a number. A hostile file can store text in a REAL column, and a
    // position that does not read costs the mark on the Lagekarte, not the Einsatz.
    private static double? NullableDouble(SqliteDataReader r, int i) => Real(r.IsDBNull(i) ? null : r.GetValue(i));

    private static double? Real(object? value) => value switch
    {
        double d => d,
        long l => l,
        _ => null,
    };

    // co_dwellings.gas_values (#410): gas id -> invariant decimal text. An entry whose key or value
    // does not parse is dropped rather than failing the whole file.
    private static Dictionary<Guid, decimal> GasValues(string json, DamageLog.Area gasmessung)
    {
        var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? [];
        var values = new Dictionary<Guid, decimal>();
        foreach (var (key, text) in raw)
        {
            if (gasmessung.Reference(key) is { } gasId && GasDefinitionJson.FromText(text) is { } value)
            {
                values[gasId] = value;
            }
        }

        return values;
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is built from compile-time schema constants at call sites; values use bound parameters.")]
    private static object?[] ReadRow(SqliteConnection cn, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        if (!r.Read())
        {
            throw new InvalidOperationException("No incident in file.");
        }

        var values = new object?[r.FieldCount];
        for (var i = 0; i < r.FieldCount; i++)
        {
            values[i] = r.IsDBNull(i) ? null : r.GetValue(i);
        }

        return values;
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is built from compile-time schema constants at call sites; values use bound parameters.")]
    private static List<T> ReadAll<T>(SqliteConnection cn, string sql, Func<SqliteDataReader, T> map)
    {
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read())
        {
            list.Add(map(r));
        }

        return list;
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is built from compile-time schema constants at call sites; values use bound parameters.")]
    private static void Run(InsertCommands inserts, string sql, Action<Action<string, object>> bind)
    {
        var cmd = inserts.For(sql);
        bind((name, value) =>
        {
            if (cmd.Parameters.Contains(name))
            {
                cmd.Parameters[name].Value = value;
            }
            else
            {
                cmd.Parameters.AddWithValue(name, value);
            }
        });
        cmd.ExecuteNonQuery();
    }

    [SuppressMessage(
        "Security",
        "CA2100",
        Justification = "Audited: SQL is built from compile-time schema constants at call sites; values use bound parameters.")]
    private static void Exec(SqliteConnection cn, SqliteTransaction tx, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// One command per distinct INSERT for the length of a save. Reusing a command, rather than
    /// building one per row, lets SQLite compile each statement once instead of once per row --
    /// the ETB alone is a row per entry, so a long Einsatz used to recompile the same INSERT
    /// hundreds of times on every save (issue #290). Parameters are created on the first row and
    /// rebound on every later one.
    /// </summary>
    private sealed class InsertCommands : IDisposable
    {
        private readonly SqliteConnection _cn;
        private readonly SqliteTransaction _tx;
        private readonly Dictionary<string, SqliteCommand> _commands = new(StringComparer.Ordinal);

        public InsertCommands(SqliteConnection cn, SqliteTransaction tx)
        {
            _cn = cn;
            _tx = tx;
        }

        [SuppressMessage(
            "Security",
            "CA2100",
            Justification = "Audited: SQL is built from compile-time schema constants at call sites; values use bound parameters.")]
        public SqliteCommand For(string sql)
        {
            if (!_commands.TryGetValue(sql, out var cmd))
            {
                cmd = _cn.CreateCommand();
                cmd.Transaction = _tx;
                cmd.CommandText = sql;
                _commands.Add(sql, cmd);
            }

            return cmd;
        }

        public void Dispose()
        {
            foreach (var cmd in _commands.Values)
            {
                cmd.Dispose();
            }
        }
    }
}
