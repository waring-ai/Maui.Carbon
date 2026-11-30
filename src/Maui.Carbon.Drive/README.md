# Waring.Maui.Carbon.Drive

Drive mode for .NET MAUI apps built with [Waring.Maui.Carbon](https://www.nuget.org/packages/Waring.Maui.Carbon): a
script or an AI agent operates the running app and sees the result. It opens pages, taps, hovers, focuses, presses keys,
types, scrolls, lists and inspects views, dumps the visual tree and saves screenshots.

Commands act on the MAUI views themselves, so drive mode needs no screen recording or accessibility permission and works
while the window is in the background.

## Set up

```sh
dotnet add package Waring.Maui.Carbon.Drive
```

Tell drive mode how to list and open your pages, then attach it to the window. Attach it in debug builds only: anyone
who can start the app with the drive argument can operate it.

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

    sealed class AppDrive : IDriveApp
    {
        static readonly string[] Routes = ["home", "settings"];

        public Page? CurrentPage => Shell.Current?.CurrentPage;

        public string Pages(string filter) =>
            string.Join('\n', Routes.Where(r => r.Contains(filter, StringComparison.OrdinalIgnoreCase)));

        public async Task<string> OpenAsync(string name)
        {
            if (!Routes.Contains(name)) throw new DriveException($"no page '{name}' (pages lists them)");
            await Shell.Current.GoToAsync("//" + name);
            return $"ok {name}";
        }
    }
}
```

`IDriveApp.TryExecuteAsync` adds commands of your own (sign in, open a panel, seed data); `Help` describes them.

## Drive

Launch the app with `--drive <dir>` or with `CARBON_DRIVE_DIR=<dir>` (on Mac Catalyst:
`open -n --env CARBON_DRIVE_DIR=<dir> MyApp.app`). Once `<dir>/ready` holds the process id, write commands, one per
line, to `<dir>/in/<name>.cmd` (write a temporary file and rename it). The answer appears in `<dir>/out/<name>.txt`;
screenshots go to `<dir>/shots`.

```text
open settings
tap "Dark mode"
shot dark
dump @CdsToggle
```

A target is `@Type` (the type or a base type), `#AutomationId` and/or text, then an optional `[n]` for the nth match.
The `help` command lists every command. An answer line starting with `error:` means that command failed and the commands
after it in the file were skipped. `quit` closes the app.

The `maui-carbon-drive` agent skill in the [repository](https://github.com/waring-ai/Maui.Carbon/tree/main/skills)
describes the commands and a client script for agents.
