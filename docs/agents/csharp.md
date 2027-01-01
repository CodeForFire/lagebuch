# C# and .NET

[AGENTS.md › C# and .NET](../../AGENTS.md#c-and-net) points here: these are the
rules for every `.cs` file, project file and package change.

The analyzers already enforce formatting and naming. The rules below are about
what they cannot see.

- **Nullability is real.**
  - Never add `#nullable disable`.
  - Never use `!` to silence a warning. Fix the flow, or annotate it with
    `[MaybeNullWhen]` or `[NotNullWhen]`.
  - Public entry points start with `ArgumentNullException.ThrowIfNull`.
- **Failure has three shapes here.** Pick one of them; do not bring in a
  `Result<T>` library.
  - `bool TryX(..., out T)` with `[MaybeNullWhen(false)]`.
  - A nullable return whose `null` is documented.
  - A typed exception, such as `CertificateChangedException`.
- **Failures surface, they are not logged.** There is no logging framework.
  - A failure becomes a bound German status or error property on the view
    model, as `ExportStatus` and `PersistenceError` do.
  - A `catch` that ends in neither that nor a rethrow is a bug.
- **Async:**
  - No `async void` outside event handlers.
  - No `.Result` or `.Wait()`. The one audited exception is the Exit hook in
    `Program.cs`.
  - Write deliberate fire-and-forget as `_ = Task`, and only where the failure
    surfaces somewhere else.
  - No `ConfigureAwait(false)`: CA2007 is off because continuations must stay
    on the UI context.
  - New I/O or network APIs take `CancellationToken cancellationToken =
    default` and pass it on.
- **Culture:**
  - Anything the user reads is formatted through the fixed `de-DE` culture in
    `src/LageBuch.Domain/Formatting.cs`.
  - Anything persisted or sent over the wire uses `InvariantCulture`.
  - Keys and identifiers compare with `StringComparison.Ordinal`.
- **Dispose deterministically.** Use `using` or `await using` for every
  `IDisposable` you own — never a manual `.Dispose()` in a `finally`; see
  [Static analysis](static-analysis.md).
  - **Tests included.** `.editorconfig` turns CA2000 off under `tests/**`, so
    the build checks none of this there. The rule still holds, and review
    flags it.
  - **Never create a disposable inline as an argument to a method that only
    reads it.** `MasterDataJson.Parse(new MemoryStream(…))` is that shape:
    `Parse` does not dispose its stream, so nothing does. Give the object a
    `using var` first, and a helper when several tests do the same:
    ```csharp
    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
    return MasterDataJson.Parse(stream);
    ```
  - **Handing it to an owner is fine.** `new StreamContent(new MemoryStream(…))`
    passes ownership on, because the content disposes its stream. What
    matters is whether the callee owns the object afterwards, not where the
    `new` appears.
- **Packages:**
  - Versions live in `Directory.Packages.props` (central package management).
    Never put a `Version` on a `PackageReference` in a `.csproj`.
  - Android and `LageBuch.Acceptance.Tests` keep their own nested props file.
  - Every project except the Android head commits a `packages.lock.json`, and
    CI restores with `--locked-mode`. A package change commits every lock file
    `dotnet restore --force-evaluate` rewrites; CI fails with `NU1004`
    otherwise.
  - A Dependabot NuGet bump needs that by hand. Dependabot rewrites only the
    lock file of the project that references the package directly, while
    every project that gets it through a project reference pins it as a
    `CentralTransitive` entry too (#642). Run `dotnet restore LageBuch.sln
    --force-evaluate` on its branch and push the result as a signed,
    signed-off commit.
  - A new dependency must earn its place in the PR description: it is
    maintained, it is licence-compatible, and its transitive tree is small.
