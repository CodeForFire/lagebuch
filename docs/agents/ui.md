# Avalonia UI

[AGENTS.md › Avalonia UI](../../AGENTS.md#avalonia-ui) points here: these are the
rules for every `.axaml`, theme and view change.

Use the `avalonia-docs` MCP described in
[AGENTS.md › Avalonia docs MCP](../../AGENTS.md#avalonia-docs-mcp) before reaching for an API from
memory. The rules below are the ones this app has learned the hard way.

- **Compiled bindings are on by default.**
  - Every `.axaml` declares `x:DataType`.
  - `x:CompileBindings="False"` needs a comment saying why.
- **Code-behind is view-only.** It may handle focus and forward events to
  commands. No state and no decisions live in `.axaml.cs`; anything a test
  should cover belongs in the view model.
- **UI text is German and inline.** There are no `.resx` files.
  - The person documenting is the *Lagebuchführer*, never "Bediener". Code
    names stay `Operator`.
  - Keep wording short and imperative. It is read in a command vehicle during
    an operation.
- **Accessibility:** every icon-only or otherwise text-less control gets an
  `AutomationProperties.Name`. `AutomationPropertiesTests` holds the line.
- **Every new top-level `Window`** calls `WindowsTitleBar.ApplyDarkMode`.
  Windows 10 gets no dark title bar otherwise.
- **Layout traps that have shipped before:**
  - **Content-sized columns over virtualized lists.** A column with
    `MaxWidth` and `HorizontalAlignment="Center"` that contains a
    virtualizing list changes width while the user scrolls. Use `Stretch`
    instead.
  - **`Transparent` gradient stops.** A stop at `Transparent` fades through
    grey. Fade to a zero-alpha stop of the same hue, as `SignalFadedColor`
    in `Theme/Tokens.axaml` does.
  - **Ragged `Auto` columns.** Row `Grid`s inside an `ItemsControl` do not
    share `Auto` widths. Use `Grid.IsSharedSizeScope` with a
    `SharedSizeGroup`.
- **Views are shared with Android.** Anything in `App.Shared` must also work
  on a phone. A desktop-only API goes behind a service interface
  implemented in `App` and `App.Android`, the way the file dialogs are.
- **Colours and text sizes come from tokens.**
  - A colour in a view is a `DynamicResource` brush that exists in both
    `Theme/Brand/Palette.Dark.axaml` and `Palette.Light.axaml`, or for a
    colour only Lagebuch has, in both `Theme/Dark.axaml` and `Light.axaml`. Look at
    a changed view in both themes: `RENDER_THEME=light` renders the light one.
  - A text size is a step of the `FontSize…` ramp through `DynamicResource`,
    never a number and never below `FontSizeTiny`. Android multiplies the ramp
    by the device's font size, so a fixed `Width` or `Height` around text cuts
    it off; `DeviceLayoutTests` checks every module at 130 % and 200 %.

## Material Design on Android

The Android app follows [Material 3](https://m3.material.io/) as far as
Avalonia 12 with the Fluent theme allows: touch targets, typography and colour
roles, states, motion and accessibility. Where Avalonia cannot do what Material
asks, get as close as the theme tokens allow and name the gap in the pull
request. The desktop app keeps the conventions of a desktop: controls 36 high,
hover, keyboard shortcuts, visible focus and the system's title bar.

A concrete rule in this file or in `AGENTS.md` wins over Material. These deviations are
deliberate, so nobody "fixes" them:

- **Upper-case button labels** (`NEUER EINSATZ`), not Material's sentence case.
- **Our own fonts**, Oswald, Barlow and JetBrains Mono, not Roboto.
- **Our own palette**, not dynamic colour (Material You).
- **No hover, right click or long press as the only way** to anything in the
  phone layout, even where Material offers them.

The views are shared, so what only a touch device needs hangs on a class that
`MainView` carries, never on a second view:

| Material 3 | Here |
|---|---|
| Minimum touch target 48 dp | `ControlHeightTouch`, applied by the `touch` class |
| Type scale | the `FontSize…` ramp, scaled by `Theme/TypeScale.cs` |
| Text at the device's font size | the `large-text` and `wide-window` classes |
| Colour roles | the brushes of the two palettes |
| Shape | `RadiusSm`, `RadiusMd`, `RadiusLg` |
| Elevation | `PanelShadow`, `OverlayShadow` |
| Reduced motion | the `reduce-motion` class; a view with `Transitions` of its own needs its own rule |

There is no Material theme package here (no `Material.Avalonia`): it would be a
third-party dependency and end the shared look of the CodeForFire apps.
