# Lagebuch architecture

Desktop and Android share the same Avalonia views and view models. To trace
an edit, follow the view's binding to its view model, then follow the session
to the device that owns the `.lagebuch` file.

## Where a change goes

| If you are changing… | Start here |
|---|---|
| A screen layout or a label | [App.Shared/Views](../src/LageBuch.App.Shared/Views/) and the shared [Theme](../src/LageBuch.App.Shared/Theme/) |
| When a button is enabled or what its command does | The matching [AppLogic/ViewModels](../src/LageBuch.AppLogic/ViewModels/) class |
| A rule that applies to both local and remote edits | [Domain/Incident.cs](../src/LageBuch.Domain/Incident.cs) and the domain types it calls |
| How an Einsatz is saved and reopened | [IncidentRepository.cs](../src/LageBuch.Persistence/IncidentRepository.cs), plus [Migrations.cs](../src/LageBuch.Persistence/Sqlite/Migrations.cs) and [SchemaGuard.cs](../src/LageBuch.Persistence/Sqlite/SchemaGuard.cs) for schema changes |
| A Stammdaten field or its JSON representation | [Persistence/MasterData](../src/LageBuch.Persistence/MasterData/) and the [schema checklist](agents/master-data-schema.md) |
| A section of the PDF report | [Documents/Sections](../src/LageBuch.Documents/Sections/) |
| What a joined device sends or receives | [SyncCommand.cs](../src/LageBuch.Sync/SyncCommand.cs), [IncidentSnapshot.cs](../src/LageBuch.Sync/IncidentSnapshot.cs) and [protocol versioning](sync-architecture.md#14-protocol-versioning) |
| How the host handles a request | [Sync.Hosting/IncidentHost.cs](../src/LageBuch.Sync.Hosting/IncidentHost.cs) |

## Project references

These are the projects under `src/` in [LageBuch.sln](../LageBuch.sln).
Each project links to its build file. The last column lists its direct
`ProjectReference` entries, with the common `LageBuch.` prefix omitted.

| Project | Responsibility | Direct references |
|---|---|---|
| [LageBuch.Domain](../src/LageBuch.Domain/LageBuch.Domain.csproj) | `Incident` holds the state of an Einsatz and enforces the rules for changing it. | None |
| [LageBuch.Persistence](../src/LageBuch.Persistence/LageBuch.Persistence.csproj) | Reads and writes SQLite incident files and manages the separate Stammdaten database and JSON format. | `Domain` |
| [LageBuch.Documents](../src/LageBuch.Documents/LageBuch.Documents.csproj) | Renders the incident report as a PDF with QuestPDF. | `Domain` |
| [LageBuch.Sync](../src/LageBuch.Sync/LageBuch.Sync.csproj) | Contains the session interface, wire protocol and client for joining an Einsatz. | `Domain` |
| [LageBuch.AppLogic](../src/LageBuch.AppLogic/LageBuch.AppLogic.csproj) | Provides the view models, application services and local incident session without depending on Avalonia. | `Domain`, `Sync`, `Persistence` |
| [LageBuch.Sync.Hosting](../src/LageBuch.Sync.Hosting/LageBuch.Sync.Hosting.csproj) | Runs the Kestrel server that applies client commands to the local session and broadcasts snapshots over SignalR. | `AppLogic`, `Sync` |
| [LageBuch.App.Shared](../src/LageBuch.App.Shared/LageBuch.App.Shared.csproj) | Contains the Avalonia application, views, controls, themes and shared view-model wiring. | `AppLogic` |
| [LageBuch.App](../src/LageBuch.App/LageBuch.App.csproj) | Starts the desktop app and supplies desktop services, including sync hosting and PDF export. | `App.Shared`, `AppLogic`, `Documents`, `Sync.Hosting` |
| [LageBuch.App.Android](../src/LageBuch.App.Android/LageBuch.App.Android.csproj) | Starts the Android app and connects the shared UI to Android services and the activity lifecycle. | `App.Shared`, `AppLogic` |
| [LageBuch.Osm](../src/LageBuch.Osm/LageBuch.Osm.csproj) | Extracts Ortsteile and Straßen from OpenStreetMap for the [Stammdaten import tool](../tools/LageBuch.OsmImport/). | `Persistence` |

## What the two apps share

Desktop starts in [Program.cs](../src/LageBuch.App/Program.cs) and Android in
[MainActivity.cs](../src/LageBuch.App.Android/MainActivity.cs). Both supply
platform services to [CompositionRoot](../src/LageBuch.App.Shared/CompositionRoot.cs),
which builds the view models. For example, the same
[`IFileDialogService`](../src/LageBuch.AppLogic/Services/IFileDialogService.cs)
opens a [desktop file picker](../src/LageBuch.App/Services/StorageProviderFileDialogService.cs)
or an [Android file picker](../src/LageBuch.App.Android/Services/AndroidFileDialogService.cs).

The shared [App](../src/LageBuch.App.Shared/App.axaml.cs) puts
[`MainView`](../src/LageBuch.App.Shared/Views/MainView.axaml) inside a
[`MainWindow`](../src/LageBuch.App.Shared/Views/MainWindow.axaml) on desktop
and gives the view directly to the Android activity. Both apps can join a
shared Einsatz. Only desktop can host one or export the PDF report.

## Following a Checkliste edit

When someone ticks a box in [ChecklistView](../src/LageBuch.App.Shared/Views/ChecklistView.axaml),
[ChecklistViewModel](../src/LageBuch.AppLogic/ViewModels/ChecklistViewModel.cs)
calls `ToggleChecklistItem` on [`IIncidentSession`](../src/LageBuch.Sync/IIncidentSession.cs).
The session determines where the edit happens.

- **On the device with the file**, [LocalIncidentSession](../src/LageBuch.AppLogic/LocalIncidentSession.cs)
  calls `Incident.ToggleChecklistItem` and queues a save.
- **On a joined device**, [RemoteIncidentSession](../src/LageBuch.Sync/RemoteIncidentSession.cs)
  sends a `ToggleChecklistItemCommand`. On the host,
  [CommandApplier](../src/LageBuch.Sync/CommandApplier.cs) calls the same
  domain method. The host saves the change and sends the updated incident
  back to the clients.

That makes `Incident.ToggleChecklistItem` the place to look if completing
the last Pflichtpunkt writes the wrong ETB entry. If the entry is correct
but the checkbox stays stale, follow the session's `Changed` event to
`ChecklistViewModel.SyncFromIncident`.

See [Network sync](sync-architecture.md) for the full command path and
[Testing Lagebuch](testing.md) for the corresponding test projects.
