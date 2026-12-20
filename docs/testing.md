# Testing Lagebuch

The application targets .NET 10. `global.json` requests SDK `10.0.0` with
`rollForward: latestFeature`, allowing later .NET 10 feature bands rather than
pinning an exact SDK. SDK differences can affect analyzer and formatting results.
Run commands from the repository root. The UI uses German text; test names and
code are English, with German terms of art (Atemschutz, Trupp, Kräfte) kept as
they appear in the UI. Use fictional incident and master data only.

## Test projects

Test projects live under `tests/`, one per application layer:

- `LageBuch.Domain.Tests`: domain rules and invariants in `LageBuch.Domain`.
- `LageBuch.Persistence.Tests`: storage and repositories in `LageBuch.Persistence`.
- `LageBuch.Documents.Tests`: document generation in `LageBuch.Documents`.
- `LageBuch.Sync.Tests`: synchronization logic in `LageBuch.Sync`.
- `LageBuch.Sync.Hosting.Tests`: the sync server host in `LageBuch.Sync.Hosting`.
- `LageBuch.Osm.Tests`: OpenStreetMap integration in `LageBuch.Osm`.
- `LageBuch.AppLogic.Tests`: view models and application logic in `LageBuch.AppLogic`.
- `LageBuch.App.Tests`: the desktop application head `LageBuch.App`.
- `LageBuch.Acceptance.Tests`: real Avalonia controls, bindings, keyboard
  interaction and rendered layouts from `App.Shared`.

Code shared between test projects is not a project of its own. Each project
pulls in the files it needs as links in its `.csproj`: source files as
`<Compile Include="..\…" Link="…" />`, data files as
`<None Include="..\…" Link="…" CopyToOutputDirectory="PreserveNewest" />` so
they reach the test output. Search for `Link=` before moving or renaming one:

- [`tests/Fixtures/`](../tests/Fixtures/) holds the fictional Stammdaten
  fixtures, `StammdatenFixture.cs` and `stammdaten-vollstaendig.json` (a
  `<None>` link).
- [`tests/Shared/`](../tests/Shared/) holds helpers several projects use,
  `CoOnlyIncidentExtensions.cs` and `CoOnlySessionExtensions.cs`; every file
  there is linked into more than one project. A new helper needed by more than
  one project goes here, not into one project to be copied.
- `VectorTileFixtures.cs` and `GeoTiffFixtures.cs` live in
  `LageBuch.Persistence.Tests` but are linked into AppLogic and Acceptance
  too; changing them changes those builds.

Other fictional examples live in `AnonymizedExampleData` and `docs/samples/`.

Acceptance uses **xunit.v3** and its own nested package configuration; the other
test projects use **xunit v2**. Check the project files and copy the conventions
of the project you are extending, not an attribute or package from another project.

## Run and narrow tests

```bash
make test
make test PROJECT=tests/LageBuch.Domain.Tests FILTER=FullyQualifiedName~FormattingTests
```

`make test` runs `LageBuch.Desktop.slnf`, excluding the Android application head.
`PROJECT` selects one project; `FILTER` becomes `dotnet test --filter`.

When narrowing, always pass `PROJECT` as well as `FILTER`, and check that the
project reports `Passed!` with a non-zero test count. A filter that matches
nothing does not fail the run, it just runs nothing, so a typo looks green.
The most common way to get there is `Name~`: the xunit adapters do not support
a `Name` property, so `Name~…` matches no test at all, whether it names a class
or a method, in the xunit v2 projects and in Acceptance's xunit.v3 alike. Use
`FullyQualifiedName~`, which matches namespace, class and method, for example
`FullyQualifiedName~FormattingTests` or
`FullyQualifiedName~TimeOfDay_is_clock_time_only`.

`FILTER` reaches `dotnet test` as a single argument, whatever it contains, so
`|` combines filters, `FILTER='FullyQualifiedName~A|FullyQualifiedName~B'`, and
embedded quotes survive, `FILTER='DisplayName~"Hauptstr. 12"'`. A `$` stays
literal too: make does not expand `FILTER='DisplayName~"Preis $10"'`.

On a full run, do not trust the tail of the log: it says `0 Error(s)` even when
a test assembly failed. Check, in this order:

1. The exit status. `make` fails when a test fails; a non-zero exit is a failure
   whatever the log says.
2. The failure marker for the verbosity you ran at. `make ci` runs
   `dotnet test --verbosity normal`, which prints `Test Run Failed`. `make test`
   runs at the default minimal verbosity, which never prints that line; a
   failed assembly shows up only as its `Failed!` summary line.
3. That every test project reports a non-zero test count: a `Passed!` line
   with `Total: N` at minimal verbosity, `Total tests: N` under
   `Test Run Successful.` at normal. An assembly that discovered no tests does
   not fail the run, so a missing project looks the same as a green one.

See also [AGENTS.md > Before you call it done](../AGENTS.md#before-you-call-it-done).

`make test-all` uses the full `LageBuch.sln`, including the Android head. It needs
the Android workload and a compatible JDK (21 or earlier), as explained in
`CONTRIBUTING.md` and `docker/README.md`. It is not a replacement for the desktop
command on a machine without that setup. CI builds the full solution on Linux
and the desktop filter on Windows.

Passing tests are one gate among several. Formatting is its own: `make ci`
does not run `dotnet format`, but CI does, so run `make format-check` before
pushing. The full list of what to run before opening a pull request, and why,
is in
[AGENTS.md > Before you call it done](../AGENTS.md#before-you-call-it-done) and
[AGENTS.md > Static analysis](../AGENTS.md#static-analysis).

## Headless Avalonia tests

`tests/LageBuch.Acceptance.Tests/TestAppBuilder.cs` registers the test
application with the assembly-level `AvaloniaTestApplication` attribute. It
uses `.UseSkia()` and:

```csharp
.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
```

`false` keeps the real Skia text/render backend so embedded custom fonts can
rasterize. The default headless drawing stub cannot realize embedded glyph
typefaces and throws on the first such text layout. No desktop display server
is needed for these tests.

Use `[AvaloniaFact]` or `[AvaloniaTheory]` for tests that need the Avalonia
dispatcher. Plain `[Fact]` is enough for logic that does not require it.
`WorkspaceRenderHelper` creates fictional workspaces and selects tabs. Existing
render tests show the usual sequence: create a window, `Show()`, run pending
`Dispatcher.UIThread.RunJobs()`, perform the interaction and assert on the real
controls or view model. Close windows and dispose resources you own.

## Inspect rendered output

The helper `BitmapSaveExtensions.SavePng` encodes an Avalonia bitmap as PNG.
Existing tests such as `FilesTabRenderTests` capture a real frame with
`Window.CaptureRenderedFrame()` and write it only when `RENDER_OUT` is set.
Use an absolute output path: test-host working directories need not be the
repository root.

```bash
RENDER_OUT="$HOME/lagebuch-render" make test PROJECT=tests/LageBuch.Acceptance.Tests FILTER=FullyQualifiedName~FilesTabRenderTests
```

Open the generated PNGs and inspect the actual layout, text, contrast and crop.
A file existing or a test passing is not a visual review. For the harness,
before/after captures, diagnostic-only probes, attachment upload and clickable
`[![alt](U)](U)` image wrapping, follow
[docs/agents/pull-request-screenshots.md](agents/pull-request-screenshots.md) as the single source of
truth. Headless screenshots do not prove native platform behavior, Android
gestures or screen-reader usability.
