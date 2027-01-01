# Static analysis

[AGENTS.md › Static analysis](../../AGENTS.md#static-analysis) holds the rules,
one line each, and how to work with CodeQL on a pull request. This file is the
detail: why each rule exists, and what to write instead. For an alert that
already exists, see [codeql-alerts.md](codeql-alerts.md).

Two tools police this code and they overlap: the build runs the .NET analyzers
at `AnalysisMode=All` plus StyleCop with `TreatWarningsAsErrors`, and CodeQL
runs the `security-and-quality` suite on every pull request. The build sees
`[SuppressMessage]` attributes and `.editorconfig` severities; CodeQL does not.
A decision recorded only in code therefore comes back as a CodeQL alert unless
it is recorded in `.github/codeql/codeql-config.yml` too.

Write code that trips neither:

- **Join paths with `Path.Join`, never `Path.Combine`.** `Path.Combine` returns
  its later argument alone once that argument turns out to be rooted, silently
  discarding the directory you meant to stay inside; `Path.Join` always
  concatenates. This is defence in depth, not a substitute for sanitising: a
  name that crosses the trust boundary — a sync peer's file name, a content
  provider's `DISPLAY_NAME`, anything read back out of an incident file — still
  goes through `IncidentFile.SanitizeFileName` or `SafeFileName.Sanitize` first.
- **Give every `catch (Exception)` a per-member `[SuppressMessage("Design",
  "CA1031", Justification = "...")]`** that says where the failure surfaces —
  a bound error string, a documented `null` contract, an event. The build
  rejects the catch without one; the justification is also what makes CodeQL's
  duplicate finding defensible instead of an open alert nobody can explain.
- **Never dispose a local by hand — put it in `using`, even when it only
  exists on some paths** (`cs/missed-using-statement`). CA2000 is satisfied by
  a `finally { x?.Dispose(); }`, so the build never objects; CodeQL does, and
  this shape has been flagged on review again and again:

  ```csharp
  FileStream? handle = null;
  try { if (OperatingSystem.IsWindows()) handle = new FileStream(…); … }
  finally { handle?.Dispose(); }
  ```

  `using` accepts `null`, so a conditional resource is still one line:
  `using var handle = OperatingSystem.IsWindows() ? new FileStream(…) : null;`.
  When the resource has to be released *before* other cleanup in a `finally`
  runs — unlock a file, then delete its directory — a `using var` declaration
  is wrong, because it disposes at the end of the method, after the `finally`.
  Use a `using (…) { … }` block inside the `try`, so its scope ends first.
  If the block never reads the object — it only has to exist, as a file lock
  does — give `using` the bare expression, `using (cond ? new X(…) : null)`;
  naming a variable nobody reads trips `cs/useless-assignment-to-local`.
  The one exception is a method that has to hand a disposable to its caller:
  CA2000 and this query pull in opposite directions there, so return plain
  data and build the object where it is used (see `HostIdentity`, #503).
- **Leave no dead locals.** `IDE0059` is a warning here and warnings are
  errors. Use `_` for a value you do not need, including inside a tuple
  deconstruction or an `out var` call.
- **Never compare `double` or `float` with `==` or `!=`** (`cs/equality-on-floats`).
  This bites hardest in UI tests, where it is tempting to find a control by a
  layout value — `OfType<StackPanel>().First(p => p.MaxWidth == 720)`. Find
  controls by `x:Name` instead, adding the name to the `.axaml` if it has none;
  that is what `OpenErrorBanner` and `RecentFilesHint` are for. Where a number
  really is the subject, assert on it with a tolerance — xUnit's
  `Assert.Equal(expected, actual, precision: 0)`, or `Math.Abs(a - b) <= 1.0` —
  and never with `Assert.Equal(0, someDouble)`, which is an exact comparison
  wearing a method call.
- **Never type-test a value against a type it already is** (`cs/useless-type-test`).
  Neither the compiler nor the analyzers warn, so `make clean ci` passes and
  the pull request's code scanning blocks it instead. Avalonia makes this easy
  to miss, because the hierarchy is deep: every `Visual` is a `StyledElement`
  and therefore an `ILogical`, so `visual is ILogical logical` is always true
  (#555). Pass the value directly — `root.IsLogicalAncestorOf(visual)`. The
  quick proof is to delete the test and build: if it still compiles, the test
  was useless.
- **Never call an API the toolchain marks obsolete.** When the warning names
  the replacement, use it — `TextBox.Watermark` → `PlaceholderText`. On the C#
  side `TreatWarningsAsErrors` already fails the build (CS0612/0618/0619), but
  Avalonia's XAML compiler logs through MSBuild and slipped past it, so
  `Directory.Build.props` escalates `AVLN5001` separately. Note that a XAML
  deprecation only surfaces on a **full** rebuild — an incremental build skips
  the XAML compile, which is how a deprecated `Watermark` once shipped
  unnoticed. If a deprecation ever genuinely has to stand, suppress that one
  occurrence with a written justification; never widen `NoWarn`.
  A `PART_` name in a control template is not an obsolete member —
  but it does change between versions, and a selector for a part that is gone
  matches nothing without any warning: Avalonia 12 calls the example text of a
  `TextBox` `PART_Placeholder`, no longer `PART_Watermark`.

These queries came back on pull request after pull request in September and
October 2026: 69 review comments across 22 PRs, every one of which had passed
`make clean ci`. Where a Roslyn rule covers part of a query, `.editorconfig`
now raises it into the build, so that part fails locally. The rest is shape to
avoid:

| Query | Shape that trips it | Write instead | Build catches |
|---|---|---|---|
| `cs/useless-upcast`, `cs/useless-cast-to-self` | `(IFoo)foo`, or `(Guid?)null` inside a tuple, to steer type inference | Give the type its own place: `IFoo key = foo;`, `Assert.Equal<(Kind, Guid?)>((Kind.A, null), …)`, `Select<TIn, TOut>(…)` | `IDE0004`, the plain casts only |
| `cs/loss-of-precision` | `14 * depth` or `tile * 256` handed to a `float`/`double`/`long` | Widen an operand first: `14f * depth`, `tile * 256.0`, `(long)a * b` | — |
| `cs/constant-condition` | A `switch` arm or `?.` that the preceding code already decided, e.g. `null =>` after a non-null pattern | Drop the arm or the `?`; cover the remaining cases with `_ =>` | `CA1508`, in part |
| `cs/reference-equality-with-object` | `b.DataContext == row`: both sides typed `object` | `ReferenceEquals(b.DataContext, row)` | — |
| `cs/missed-readonly-modifier` | A field assigned only in the constructor | `readonly` | `IDE0044` |
| `cs/empty-catch-block` | `catch (X) { }` | A comment inside the block saying why the failure may vanish, or the failure surfacing as in [C# and .NET](csharp.md) | — |
| `cs/catch-nullreferenceexception` | `catch (NullReferenceException)` | Check for `null` before the call | — |
| `cs/complex-block` | Four loops or `if`s with bodies one after another in one block | Pull the repeated loop into a helper | — |
