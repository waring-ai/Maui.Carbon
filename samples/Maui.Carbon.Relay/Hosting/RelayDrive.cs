using Maui.Carbon.Relay.Abstractions;
using Maui.Carbon.Relay.Models;
using Maui.Carbon.Relay.Services;
using Maui.Carbon.Relay.ViewModels;
using Maui.Carbon.Samples.Diagnostics;

namespace Maui.Carbon.Relay.Hosting;

/// <summary>
/// Relay's drive mode (tools/relay-drive.sh): <see cref="DriveMode"/> runs the commands; this opens Relay's screens
/// through the navigator (signing in first when the login page shows) and adds commands for the header panels, the About
/// modal, going back, signing in and out, and Relay's theme setting. The live notification timer is off.
/// </summary>
public static class RelayDrive
{
    public static bool IsRequested => LaunchArgs.Get("--drive", "CARBON_DRIVE_DIR") is not null;

    public static void AttachIfRequested(Window window, IServiceProvider services)
    {
        if (!IsRequested) return;
        LiveFeedTimer.Enabled = false;
        DriveMode.AttachIfRequested(window, new Drive(new RelaySession(services)));
    }

    static readonly string[] Detail = [Routes.IssueDetail, Routes.CreateIssue];

    sealed class Drive(RelaySession app) : IDriveApp
    {
        public Page? CurrentPage => null;

        public IEnumerable<Element> ExtraRoots => [];

        public string Help => """
            Relay:
            open <route> [issue key]    a screen; signs in first. issue opens an issue (default: one with every section)
            panel notifications|switcher|account|assistant|none   open or close a header panel
            about                       open the About modal
            back                        leave a detail screen
            login | signin              show the login page, or sign in as the demo user
            theme white|g10|g90|g100    Relay's theme setting
            """;

        public string Pages(string filter) =>
            string.Join('\n', Routes.TopLevel.Concat(Detail)
                .Where(r => filter.Length == 0 || r.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Select(r => r == Routes.IssueDetail ? $"{r} [key]  (e.g. {app.DetailKey})" : r));

        public async Task<string> OpenAsync(string name)
        {
            var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) throw new DriveException("open <route> (pages lists them)");
            var route = Routes.TopLevel.Concat(Detail).FirstOrDefault(r => string.Equals(r, parts[0], StringComparison.OrdinalIgnoreCase))
                ?? throw new DriveException($"no route '{parts[0]}' (pages lists them)");
            object? parameter = route == Routes.IssueDetail ? (parts.Length > 1 ? parts[1].ToUpperInvariant() : app.DetailKey) : null;
            if (parameter is string key && !app.Get<IIssueService>().All.Any(i => i.Key == key)) throw new DriveException($"no issue '{key}'");
            await app.EnsureSignedInAsync();
            app.ClosePanels();
            await app.Navigator.NavigateAsync(route, parameter);
            await LoadedAsync();
            return parameter is null ? $"ok {route}" : $"ok {route} {parameter}";
        }

        async Task LoadedAsync()
        {
            for (var i = 0; i < 250 && app.Navigator.CurrentView is not VisualElement { IsLoaded: true }; i++) await Task.Delay(20);
        }

        public async Task<string?> TryExecuteAsync(string verb, string rest)
        {
            switch (verb)
            {
                case "panel":
                    if (!Enum.TryParse<ShellPanel>(rest, ignoreCase: true, out var panel)) throw new DriveException($"no panel '{rest}'");
                    await app.EnsureSignedInAsync();
                    app.Shell.ActivePanel = panel;
                    return $"ok panel {panel}";
                case "about":
                    await app.EnsureSignedInAsync();
                    app.Shell.ShowAboutCommand.Execute(null);
                    return "ok about";
                case "back":
                    if (!app.Navigator.CanGoBack) throw new DriveException($"{app.Navigator.CurrentRoute} has nothing to go back to");
                    await app.Navigator.GoBackAsync();
                    await LoadedAsync();
                    return $"ok {app.Navigator.CurrentRoute}";
                case "login":
                    app.ShowLogin();
                    return "ok login page";
                case "signin":
                    await app.EnsureSignedInAsync();
                    return $"ok signed in ({app.Navigator.CurrentRoute})";
                case "theme":
                    if (!Enum.TryParse<ThemeChoice>(rest, ignoreCase: true, out var theme)) throw new DriveException($"no theme '{rest}'");
                    app.Get<IThemeService>().Apply(theme);
                    return $"ok theme {theme}";
                default:
                    return null;
            }
        }
    }
}
