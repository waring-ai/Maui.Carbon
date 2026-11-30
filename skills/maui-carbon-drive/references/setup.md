# Add drive mode to an app

## Package

```sh
dotnet add package Waring.Maui.Carbon.Drive
```

Use the same version as `Waring.Maui.Carbon`: both ship together and the drive package depends on that version. The
public types are in the `Maui.Carbon.Drive` namespace.

## Attach

Call `DriveMode.AttachIfRequested(window, app)` once per window, where the window is created. It does nothing unless the
app was launched with `--drive <dir>` or with `CARBON_DRIVE_DIR` set, and returns whether it attached. Attach in debug
builds only: anyone who can launch the app with the argument can operate it.

```csharp
using Maui.Carbon.Drive;

public partial class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell());
#if DEBUG
        DriveMode.AttachIfRequested(window, new AppDrive());
#endif
        return window;
    }
}
```

`DriveMode.RequestedDirectory` is non-null when the app was launched to be driven. Use it to switch off things that
would disturb a driven session: live timers that add rows, onboarding prompts, a "what's new" dialog, or sign-in to a
real backend.

## IDriveApp

`IDriveApp` tells drive mode about the app. Only `Pages` and `OpenAsync` must be written:

| Member | Purpose | Default |
|---|---|---|
| `string Pages(string filter)` | what `open` takes, one per line, filtered by `filter` when not empty | (required) |
| `Task<string> OpenAsync(string name)` | open a page, and answer which (`"ok settings"`); throw `DriveException` when there is none | (required) |
| `Page? CurrentPage` | the page commands act on | the window's page |
| `IEnumerable<Element> ExtraRoots` | views outside that page that targets also match, after the page (a Shell flyout) | none |
| `string Help` | lines for the app's own commands, shown by `help` | empty |
| `Task<string?> TryExecuteAsync(string verb, string rest)` | run one of the app's own commands, or return null when `verb` is not one | null |

`TryExecuteAsync` runs before the built-in commands, so it can also replace one, such as `theme` when the app keeps its
own theme setting. `verb` is the first word, lower case; `rest` is the rest of the line. Throw `DriveException` with a
short message when a command cannot run: drive mode answers `error: <message>` and skips the rest of the call.

Make `OpenAsync` wait until the page has loaded (its view's `IsLoaded`, or its view model's first load), so the next
command sees it. If a page needs a parameter (an id), take it after the route: `open issue ATL-138`.

### Shell app

```csharp
sealed class AppDrive : IDriveApp
{
    static readonly string[] Routes = ["home", "orders", "settings"];

    public Page? CurrentPage => Shell.Current?.CurrentPage;

    // Lets targets match the flyout's items too.
    public IEnumerable<Element> ExtraRoots => Shell.Current?.FlyoutContent is Element flyout ? [flyout] : [];

    public string Pages(string filter) =>
        string.Join('\n', Routes.Where(r => filter.Length == 0 || r.Contains(filter, StringComparison.OrdinalIgnoreCase)));

    public async Task<string> OpenAsync(string name)
    {
        var route = Routes.FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new DriveException($"no page '{name}' (pages lists them)");
        await Shell.Current.GoToAsync("//" + route);
        return $"ok {route}";
    }
}
```

### App with its own navigator

An app that swaps views inside one frame (a `CdsUIShell` whose `Body` a navigator replaces) leaves `CurrentPage` at the
default and opens routes through its navigator, signing in first when it must:

```csharp
sealed class AppDrive(IServiceProvider services) : IDriveApp
{
    INavigator Navigator => services.GetRequiredService<INavigator>();

    public string Help => """
        MyApp:
        open <route> [id]           a screen; signs in first
        signin                      sign in as the demo user
        panel notifications|none    open or close a header panel
        """;

    public string Pages(string filter) =>
        string.Join('\n', Navigator.Routes.Where(r => filter.Length == 0 || r.Contains(filter, StringComparison.OrdinalIgnoreCase)));

    public async Task<string> OpenAsync(string name)
    {
        var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || !Navigator.Routes.Contains(parts[0])) throw new DriveException($"no route '{name}' (pages lists them)");
        await SignInAsync();
        await Navigator.NavigateAsync(parts[0], parts.Length > 1 ? parts[1] : null);
        for (var i = 0; i < 250 && Navigator.CurrentView is not VisualElement { IsLoaded: true }; i++) await Task.Delay(20);
        return $"ok {name}";
    }

    public async Task<string?> TryExecuteAsync(string verb, string rest)
    {
        switch (verb)
        {
            case "signin":
                await SignInAsync();
                return "ok signed in";
            case "panel":
                // ... open the named panel, or throw new DriveException($"no panel '{rest}'")
                return $"ok panel {rest}";
            default:
                return null;
        }
    }

    Task SignInAsync() => Task.CompletedTask; // the app's demo sign-in
}
```

`INavigator`, its members and `SignInAsync` stand for the app's own types.

## Make the app easy to drive

- Give controls an agent will act on an `AutomationId` (`#save`), especially when the same text appears more than once.
- Give icon-only controls a semantic description: it is also the text a target matches.
- Offer sample or offline data behind a launch setting, so pages show something without a backend. Pass it with
  `drive.sh start <app> --env NAME=VALUE`.
- Write the app's log to a known directory, so a driven session can check it for errors after each step.

## Protocol

`drive.sh` implements this; another client only needs files:

- The app creates `<dir>/in`, `<dir>/out` and `<dir>/shots`, then writes its process id to `<dir>/ready` once it reads
  commands. It removes `ready` when it quits through `quit`.
- Write the commands, one per line, to `<dir>/in/<name>.tmp`, then rename it to `<name>.cmd`. Files run in name order,
  one at a time.
- The answer appears as `<dir>/out/<name>.txt`: each command as `> command`, then its answer. A line starting with
  `error: ` ends the file.
- On Mac Catalyst, `open -n --env CARBON_DRIVE_DIR=<dir> MyApp.app` launches a new instance with the variable. Elsewhere,
  start the executable with `--drive <dir>` or the variable set.
