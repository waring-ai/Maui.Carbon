# Maui.Carbon

An unofficial .NET MAUI implementation of IBM's [Carbon Design System](https://carbondesignsystem.com) (v11):
the four themes (White, Gray 10, Gray 90, Gray 100) with nestable theme zones, the layering model, the IBM Plex type
scale, Carbon icons and the Carbon component set, for Android, iOS, Mac Catalyst and Windows.

> Not affiliated with or endorsed by IBM. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Getting started

```bash
dotnet add package Waring.Maui.Carbon
```

The package ID is `Waring.Maui.Carbon`; the assembly and namespace are `Maui.Carbon`.

`MauiProgram.cs`:

```csharp
builder
    .UseMauiApp<App>()
    .UseCarbon();          // registers IBM Plex, the Carbon handlers and the page overlay host
```

`App.xaml`:

```xml
<Application xmlns:cds="https://github.com/waring-ai/Maui.Carbon" ...>
    <Application.Resources>
        <cds:CdsResources Theme="White" />
    </Application.Resources>
</Application>
```

A page:

```xml
<ContentPage xmlns:cds="https://github.com/waring-ai/Maui.Carbon" ...>
    <VerticalStackLayout Padding="32" Spacing="24">
        <cds:CdsText Text="Create cluster" TypeStyle="Heading05" />
        <cds:CdsTextInput Label="Cluster name" Placeholder="e.g. prod-eu-de-1" />
        <cds:CdsButton Text="Create cluster" Icon="Add" Clicked="OnCreate" />
    </VerticalStackLayout>
</ContentPage>
```

To let a script or an agent operate the running app and take screenshots (debug builds), add
`Waring.Maui.Carbon.Drive` and call `DriveMode.AttachIfRequested(window, app)` where the window is created; see
[its README](src/Maui.Carbon.Drive/README.md) and the `maui-carbon-drive` skill.

## Components

Every public control is prefixed `Cds` (`CdsButton`, `CdsDataTable`) and lives in the `Maui.Carbon` namespace
(XAML: `xmlns:cds="https://github.com/waring-ai/Maui.Carbon"`). The gallery has a page for each.

| Category | Components |
|---|---|
| Foundations | `CdsResources`, `CdsThemeManager`, `CdsTheme`, `CdsLayer`, `CdsText`, `CdsIcon`, tokens (`CdsColorKeys`, `CdsSpacing`, `CdsSizing`, `CdsTypeStyle`, `CdsDuration`, `CdsEasing`) |
| Actions | Button, ButtonSet, IconButton, CopyButton, Menu, OverflowMenu, MenuButton, ComboButton |
| Forms | Form (FormGroup, FormItem, FormLabel), TextInput, PasswordInput, TextArea, NumberInput, Search, Select, Dropdown, ComboBox, MultiSelect, Checkbox, CheckboxGroup, RadioButtonGroup, Toggle, Slider, DatePicker, TimePicker, FileUploader |
| Fluid forms | FluidForm and the Fluid variants of the text, number, search, select, time, dropdown, combo box, multi-select and date inputs |
| Data | DataTable (+ Table primitives), DataTableSkeleton, Pagination, PaginationNav, TreeView, StructuredList, ContainedList, Accordion, CodeSnippet, OrderedList / UnorderedList |
| Charts | SimpleBarChart, GroupedBarChart, StackedBarChart, LineChart, AreaChart, StackedAreaChart, SparklineChart, ScatterChart, BubbleChart, LollipopChart, ComboChart, HistogramChart, BoxplotChart, BulletChart, PieChart, DonutChart, GaugeChart, MeterChart, RadarChart, HeatmapChart, TreemapChart, CirclePackChart, TreeChart, AlluvialChart, WordCloudChart, NetworkDiagram, ParallelCoordinatesChart, ChoroplethChart, ProportionalSymbolMap, ConnectionMap (Carbon Charts 1.27, drawn natively: tooltips, legend isolation, keyboard and screen-reader data cursor, show as table, fullscreen, CSV/PNG/JPG export) |
| Navigation | UIShell (Header, SideNav, Switcher...), HeaderPanel, PageHeader, Tabs, Breadcrumb, ContentSwitcher, Link |
| Containers | Tile, ClickableTile, ExpandableTile, SelectableTile, RadioTile / TileGroup |
| Overlays | Modal (+ ComposedModal), Dialog, Popover, Tooltip, Toggletip, DefinitionTooltip |
| Feedback | InlineNotification, ActionableNotification, ToastNotification (`CdsToast.Show`), Callout, Tag, DismissibleTag, OperationalTag, SelectableTag, BadgeIndicator, IconIndicator, ShapeIndicator, Loading, InlineLoading, ProgressBar, ProgressIndicator, SkeletonText, SkeletonPlaceholder, SkeletonIcon |
| AI | AILabel (+ content and actions, `CdsAiTreatment`), AISkeleton, ChatButton |
| Layout | Grid (2x grid, breakpoints), Stack, AspectRatio, Heading / Section |

The gallery's **Patterns** section composes them into Carbon's product patterns (create form, resource list,
settings, filtering, empty states, loading, notifications, confirmation, read-only and disabled, overflow content,
login).

## How it works

- **Theming**: color tokens are dynamic resources. `CdsResources` holds the app theme; `CdsTheme` zones and `CdsLayer`
  scopes re-bind them for a subtree, so components only ever reference the `-01` tokens.
- **Interaction**: each control draws its own visuals and lays an invisible native button (`CdsHitTarget`) over them,
  which gives real keyboard focus, Tab order, Enter/Space and screen-reader roles on every platform.
- **Overlays**: every `ContentPage` gets a `CdsOverlayHost` through an implicit page style; menus, list boxes,
  popovers, tooltips, modals and toasts open there, mirror the theme and layer of their trigger, and route Escape and
  arrow keys.
- **Metrics**: the library publishes `System.Diagnostics.Metrics` instruments on the meter `Maui.Carbon`
  (names in `CdsMetrics`): draws of self-drawing views, `ApplyVisuals` runs, measure and arrange passes, coalesced
  rebuilds, activations, theme switches and loading-animation frames, each tagged with the control type. They cost one
  flag check until a `MeterListener`, `dotnet-counters monitor --counters Maui.Carbon` or OpenTelemetry listens.
  Optimized iOS, Mac Catalyst and Android builds trim metrics away unless the app sets `<MetricsSupport>true</MetricsSupport>`.
- **Faster Objective-C calls**: on iOS and Mac Catalyst the package turns on the SDK's typed P/Invoke wrappers
  (`--require-pinvoke-wrappers`) for your app's Release builds (Hot Reload compatible builds, by default every Debug
  build but NativeAOT, cannot use them), so binding calls skip the generic trampoline's per-call signature lookup
  (about a third less main-thread time in the Relay sample, for about 72 KB more executable). Set
  `<CarbonTypedObjCWrappers>false</CarbonTypedObjCWrappers>` to keep the SDK's default, for example if an SDK update
  fails to compile the generated wrappers.
- **Requirements**: .NET 11 with the MAUI workload (Microsoft.Maui.Controls 11.0.10 or later). On iOS/macOS 27 your
  app must adopt the UIScene lifecycle (see the gallery's `Platforms/*/Info.plist` and `SceneDelegate.cs`).

## Themes and layers

- Switch the app theme at runtime: `CdsThemeManager.SetTheme(CdsThemeName.G100)` (or `FollowSystem()`).
- Re-theme a region: `<cds:CdsTheme Theme="G90">…</cds:CdsTheme>`. Zones nest and reset layering.
- Step a surface up a layer: `<cds:CdsLayer>…</cds:CdsLayer>`. Components always use the `-01` tokens; the nearest
  layer decides whether they resolve to `-02` or `-03`.
- Use tokens, never hex values: `BackgroundColor="{DynamicResource CdsLayer01}"`,
  `Padding="{x:Static cds:CdsSpacing.Spacing05}"`, `<cds:CdsText TypeStyle="BodyCompact01" />`.

## Differences from the web components

- **Tables**: a `CdsDataTable` is virtualized: it builds only the rows in view and re-binds them as the body scrolls,
  and sorts, searches and selects 10,000+ rows instantly. With `StickyHeader="True"` it owns its scrolling; inside a
  vertical `ScrollView` it follows the page's scrolling (`VirtualizeInScrollView`, on by default). Cell and
  expanded-row templates are re-used for other rows, so bind everything they show to the item (state a template keeps
  on its own is lost when its row scrolls away). Virtualized rows are one line high and rows out of view are not in the
  accessibility tree. A table outside any scroll view, with an `Auto` column, or with `VirtualizeInScrollView="False"`
  builds every row, so page large data sets with `CdsPagination`. Columns take fixed or star widths rather than sizing to their
  content; a table whose columns need more than the available width scrolls sideways, as Carbon's does.
- **Modals** cover the page they open on. The scrim cannot cover native Shell chrome (navigation bar, flyout); use
  `CdsUIShell` for a fully Carbon-styled frame.
- **Keyboard**: on Mac Catalyst, Tab focus follows the macOS *Keyboard navigation* setting.
- **Verification**: the gallery is run and screenshot-reviewed on Mac Catalyst in all four themes. iOS, Android and
  Windows are compiled (CI builds them) but have not yet been reviewed on a device.

## Repository

| Path | What |
|---|---|
| `src/Maui.Carbon` | the library (NuGet package) |
| `samples/Maui.Carbon.Gallery` | the gallery app: every component in every theme, plus Carbon's patterns |
| `samples/Maui.Carbon.Daylight` | Daylight Energy, a live solar portfolio with six operator views, linked equipment telemetry and shift reports, plus a six-screen stress lab that pushes the framework to its limits |
| `samples/Maui.Carbon.Relay` | Relay, a mock project and issue tracker: a whole app on `CdsUIShell` with MVVM (CommunityToolkit.Mvvm), DI and an in-memory backend |
| `samples/Maui.Carbon.Relay.Core` | Relay's models, mock services and view models (plain `net11.0`, no MAUI) |
| `tests/Maui.Carbon.Relay.Tests` | unit tests for Relay's logic and view models |
| `tests/Maui.Carbon.Tests` | unit tests (tokens, theming, layers, component logic) |
| `tools/Maui.Carbon.Generator` | regenerates `src/Maui.Carbon/Generated` from `design/carbon` |
| `design/carbon` | the Carbon design-system snapshot this port is built from |
| `CONVENTIONS.md` | how components are built |

Build and test: `tools/verify.sh` (add `--samples` to build Gallery, Relay and Daylight; `--fast` for the inner loop).
Run the gallery: `dotnet build samples/Maui.Carbon.Gallery -t:Run -f net11.0-maccatalyst -r maccatalyst-arm64`.
On a Mac with only the Mac Catalyst workload installed, set `<CarbonIncludeIos>false</CarbonIncludeIos>` in a property group in the repository root’s `Directory.Build.local.props`.
Run Daylight Energy with `dotnet run --project samples/Maui.Carbon.Daylight -f net11.0-maccatalyst`. Each foreground second advances the local simulation by one minute across 48 sites, 384 arrays and 3,072 inverters. A site directory row updates in place while its position stays stable until you reapply sorting or filters. Open Harbour Atlantic to investigate inverter A1.1, acknowledge its derating, compare it with a peer and publish a handover. The simulation starts fresh in each window.

For the sustained UI exercise, run `tools/daylight-exercise.sh`. It builds Release, cycles through the six screens at two window sizes for 30 minutes, and writes screenshots and telemetry under `out/daylight-exercise`. Set `DAYLIGHT_EXERCISE_SECONDS=20` for a smoke run.

Daylight's stress lab, below a divider in the side nav, loads each part of the framework far past a normal screen. Every screen runs live from the same simulation:

| Screen | What it pushes |
|---|---|
| Inverter matrix | one virtualized `CdsDataTable` of all 3,072 inverters, sortable, searchable, selectable and expandable, with indicator, progress-bar and sparkline cells that rebind every simulated minute |
| Telemetry wall | 31 live charts, every chart family including maps, network, alluvial, parallel coordinates and a 48-series line chart, at a selectable refresh rate, with a toggle for every loading skeleton at once |
| Array mosaic | up to 384 live clickable tiles with indicators, progress bars and sparklines on the 2x grid, rebuilt on each density change, optionally in four nested theme zones, with an app-wide theme cycle |
| Dispatch planner | a long form with every Carbon input kind, a crew roster that grows 100 rows at a time, validation on submit, a confirmation modal and dispatched orders in an accordion |
| Alarm console | an alarm storm of up to ten times the usual rate, feeding a live table, a 48-item accordion, a scrolling log, actionable notifications, toasts (including a burst of 25) and the header's notifications panel |
| Framework telemetry | the `Maui.Carbon` meter read live: draws, measures, arranges and rebuilds per second and per component, theme switch times, heap, GC and the simulation tick |

Set `DAYLIGHT_ROUTE` to a screen's position in the side nav (0 to 11; 6 to 11 are the stress lab) to open it at launch. The exercise drives these screens too and asserts that each one kept up. Alongside `telemetry.csv` it writes `stress.csv`, which has one row per stress action. Each row gives the action's time on the UI thread, the draws, measures, arranges and rebuilds it caused, and its most expensive components.

Run Relay: `dotnet build samples/Maui.Carbon.Relay -t:Run -f net11.0-maccatalyst -r maccatalyst-arm64` (sign in as
`maya.chen@relay.dev` with any password of 6+ characters). Relay writes a Serilog text log, `relay-<date>.log`, to
`Logs/<app id>` under its app data directory (on Mac Catalyst `~/Library/Logs/ai.waring.mauicarbon.relay`), or to
`RELAY_LOG_DIR` when set; check it for `[ERR]` and `[FTL]` lines after a test session.
Screenshot every gallery page: `tools/snapshots.sh out/shots white,g10,g90,g100 Release` (after a `-c Release` build);
every Relay screen: `APP=relay tools/snapshots.sh out/relay white,g100`.
Check a change by hand from a script: `tools/gallery-drive.sh start` launches the gallery in drive mode (after a
`-c Release` build, or add `--build`), then `tools/gallery-drive.sh 'open forms-dropdown' 'tap @CdsDropdown [2]' 'key down'
'key enter' 'shot picked'` opens pages, taps, hovers, focuses, presses keys, types and scrolls, and saves screenshots to
`out/drive/shots` or dumps the visual tree; the app stays open between calls (`help` lists the commands, `stop` quits).
`tools/relay-drive.sh` does the same for Relay (`out/relay-drive/shots`), with `open issues`, `open issue ATL-138`, `panel
notifications`, `about`, `back`, `login` and `signin` on top (opening a screen signs in first).
Profile every gallery page: `tools/profile-gallery.sh` walks the sidebar under dotTrace's Timeline mode and writes
`out/profile/<time>/walk-report.md` (slowest pages, longest main-thread stalls, allocations, native views per Carbon control) and `trace/gallery-walk.dtt`;
`--profiler none` for unprofiled timings, `--help` for filters and passes. dotTrace's Sampling mode and dotMemory
(`--profiler sampling|memory`) currently lose the Mac Catalyst app right after start-up and collect nothing.
`tools/profile-relay.sh` walks Relay the same way (same options and report): sign-in, every screen, then the header
panels and modals (`--category Screens|Overlays`); `--passes 2` shows what revisiting a kept screen costs.
Both build Mac Catalyst only, so they need no iOS workload; the walk engine both apps compile is in
`samples/Shared/Diagnostics`, and drive mode is the `Waring.Maui.Carbon.Drive` package (`src/Maui.Carbon.Drive`).
Exercise Relay to catch framework faults (every screen, state, theme and window size; layout overflow, contrast, leaks,
UI hangs, crashes, every logged warning attributed to the step that caused it, and a "Carbon metrics" section naming the
components that draw, lay out, re-apply visuals or rebuild the most and what keeps drawing on a settled screen):
`tools/relay-exercise.sh out/exercise` after a `-c Release` build (`QUICK=1` for 2 themes x 2 sizes, ~8 minutes).

After updating `design/carbon/tokens.json` or the icons, regenerate with
`dotnet run --project tools/Maui.Carbon.Generator`.

## Agent skills

Three skills ship with the repository:

- [Maui.Carbon](skills/maui-carbon/SKILL.md) (`maui-carbon`) covers using the library: setup, the
  [component catalog](skills/maui-carbon/references/components.md) with source and gallery paths,
  bindings, themes, layers, tables, charts and overlays.
- [Maui.Carbon design](skills/maui-carbon-design/SKILL.md) (`maui-carbon-design`) covers designing with Carbon:
  a workflow for new screens, foundations (layers, color, type, spacing, grid, motion) in Maui.Carbon terms, choosing
  components by need, patterns, content, accessibility, data visualization and a review checklist.
- [Maui.Carbon drive](skills/maui-carbon-drive/SKILL.md) (`maui-carbon-drive`) covers operating a running app from the
  shell with drive mode (the `Waring.Maui.Carbon.Drive` package): launching it, tapping, typing, inspecting the visual
  tree and taking screenshots, with a client script (`scripts/drive.sh`) and how to add drive mode to an app.

To use them with Codex, copy `skills/maui-carbon`, `skills/maui-carbon-design` and `skills/maui-carbon-drive` into `.agents/skills/` in your
consuming project (or your user-level skills directory). Copy the whole folders, including `references` and `scripts`. The skills are written for apps that reference the NuGet package:
they look members up in the package's XML documentation and read examples from this repository at the matching tag.
You can also read the skills directly here.
