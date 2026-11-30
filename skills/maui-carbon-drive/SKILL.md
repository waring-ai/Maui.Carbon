---
name: maui-carbon-drive
description: Operate a running .NET MAUI app built with Maui.Carbon from the shell and see the result, through drive mode (package Waring.Maui.Carbon.Drive). Use to check a UI change in the real app, take screenshots of pages and open states, tap, hover, focus, type, press keys and scroll, list or inspect views and dump the visual tree, or reproduce a UI bug step by step. Also use to add drive mode to an app (IDriveApp, DriveMode.AttachIfRequested). For building screens use the maui-carbon skill.
---

# Maui.Carbon drive mode

Drive mode lets you operate a running app and look at what it shows. You launch the app with a drive directory and
write commands to it, and the app writes back what each command did. `shot` saves a PNG that you can open and look
at. Commands act on the MAUI views themselves, so drive mode needs no screen recording or accessibility permission, and
the window can stay in the background.

The app must reference `Waring.Maui.Carbon.Drive` and call `DriveMode.AttachIfRequested`. If it does neither, set it up
first ([setup](references/setup.md)). Look for `IDriveApp` in the app's code: the class that implements it lists the
app's pages and any commands of its own.

## Drive an app

`scripts/drive.sh` (next to this file) launches the app and sends commands. It needs a window server, so run it outside
any sandbox. Copy it to the project or call it by its path.

```sh
drive.sh start path/to/MyApp.app                 # Mac Catalyst bundle; or an executable
drive.sh pages                                    # what open takes
drive.sh 'open settings' 'dump depth=6'           # commands run in order; each answer is printed under "> command"
drive.sh 'tap "Dark mode"' 'shot dark'            # then open the PNG named in the answer
drive.sh stop
```

- `start` takes `--env NAME=VALUE` (repeatable) for the app's own settings, such as an offline mode or a log directory,
  `--front` to bring the window forward, and `-- <arguments>` for the app. It waits until the app reads commands.
- The app stays open between calls, so state carries over: an open menu, typed text, the scroll position. Start it once
  and send many calls.
- `CARBON_DRIVE_DIR` sets the drive directory (default `$TMPDIR/carbon-drive`). Use one directory per app to drive two
  at once. Screenshots go to `<dir>/shots`.
- A call exits 1 when a command fails. Its answer line starts with `error:`, and the commands after it in the same call
  are skipped, so a later `shot` cannot show a state the failed step never reached.
- `CARBON_DRIVE_TIMEOUT` (seconds, default 60) bounds the wait for one call.
- Build the app first, in Debug if drive mode is attached under `#if DEBUG`. Mac Catalyst bundles are in
  `bin/<Configuration>/<tfm>/maccatalyst-<arch>/<Name>.app`.

## Commands

| Command | What it does |
|---|---|
| `pages [filter]` | list what `open` takes |
| `open <page>` | go to a page, then wait for it to settle |
| `tap <target>` | activate a button, a Carbon control's hit target or a tap gesture, as a click does |
| `hover <target>` / `unhover` | set or clear a Carbon control's hover state |
| `focus <target>` | give a control or input keyboard focus |
| `key <name>` | `esc enter space up down left right home end tab pageup pagedown delete`; `shift+tab`, `shift+<key>` |
| `type <text>` | type into the focused input, else send the characters to the page (type-ahead in lists and menus) |
| `fill <target> = <text>` | set the text of the input at or inside the target |
| `scroll <dy>` / `top` / `bottom` / `to <target>` | scroll the page's main scroll view, or bring a view into view |
| `close` | close every open overlay (menus, popovers, modals) |
| `shot [name] [window\|<target>]` | save a PNG of the page, the whole window or one view |
| `find <target>` | list the matches with their bounds and state |
| `state <target>` | one match's flags, its Carbon control and hit targets, and its native view |
| `dump [all] [depth=N] [<target>]` | the visual tree (shown views only, unless `all`) |
| `overlays` | the page's open overlays |
| `theme white\|g10\|g90\|g100` | switch the Carbon theme |
| `hitmap <name> [step]` | what the platform's hit test reaches every `step` points, to `<name>.txt` (iOS and Mac Catalyst) |
| `wait <ms>` / `settle <ms>` | pause, or set the pause after each action (default 300 ms) |
| `help` | the commands, including the app's own |
| `quit` | close the app |

Lines starting with `#` are comments. The app can add commands of its own or replace built-in ones, such as signing in
or opening a panel. `help` lists them after the built-in commands.

## Targets

A target is any of `@Type`, `#AutomationId` and text, in that order, then an optional `[n]` for the nth match:

- `@CdsButton` matches the type or any base type, by name. `@CdsControl` matches every Carbon control.
- `#save` matches `AutomationId`.
- Text matches labels, button text, input text and placeholders, and semantic descriptions. An exact match (ignoring
  case) wins over one that contains the text. Quote text that starts with `@` or `#` or ends in `[n]`.
- `[2]` picks the second match in tree order. `find` shows the numbering.

Only shown views match: hidden views, and pages the app keeps hidden in the background, do not. Targets search the
current page first, then any other roots the app adds, such as a side nav. `tap` and `hover` on text act on the Carbon
control around the text.

## How to work

1. `start`, then `pages` and `open` the page you need.
2. Look before acting. `find @CdsButton` or `dump depth=8` shows what is there and what the targets are called. Prefer
   `#AutomationId` or exact text over `[n]`, which shifts when the page changes.
3. Act, then check the answer. `tap` names the view it activated (`ok tapped CdsHitTarget "Save" ... in CdsButton`).
   Check it is the one you meant.
4. Verify with `state`, `overlays` or `find`, then `shot`, and open the PNG to see it. Put the action and the `shot`
   in the same call, so the picture is taken right after the step it shows.
5. `stop` when done, so the next `start` gets a fresh app.

To check a fix, reproduce the bug with the same commands before and after the change. Save the commands to a file and
send it with `drive.sh < steps.txt`.

## Limits

- Taps, focus and keys go through MAUI and Carbon, not the operating system's input queue. Platform behavior is
  approximated: the native Tab order (`key tab` follows reading order), text editing inside a native input (`type`
  appends text; `fill` replaces it), and gestures other than taps. Check those by hand when they matter.
- `key` is answered `handled by Carbon` when a Carbon control or overlay took it, else `not handled`. An unhandled Enter
  or Space activates the focused hit target, as the platform does.
- `shot` without a target captures the current page at its laid-out size. Use `shot <name> window` to include the
  shell around it, such as a header, a side nav or a modal.
- Overlays fade in. Drive mode waits for them before it answers, but an animation of the app's own can need `wait`.
- A capture needs the window on screen. When `shot` answers that the capture returned nothing, check that the window is
  not minimized.
