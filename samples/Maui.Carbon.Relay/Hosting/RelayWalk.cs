using Maui.Carbon.Relay.Abstractions;
using Maui.Carbon.Relay.Pages;
using Maui.Carbon.Relay.Services;
using Maui.Carbon.Relay.ViewModels;
using Maui.Carbon.Samples.Diagnostics;

namespace Maui.Carbon.Relay.Hosting;

/// <summary>
/// Relay's walk mode (tools/profile-relay.sh, with <see cref="PageWalk"/> doing the walk): signs in, visits every screen in
/// side-nav order with the two detail screens, then opens each header panel and modal. Mock latency and the live
/// notification timer are off, so the numbers are the UI's.
/// </summary>
/// <remarks>
/// A screen stop counts the screen's own view (the navigator's current view), not the app frame around it; the first stop
/// (sign-in and the dashboard) counts the whole page, frame included. A panel stop counts the header panel with everything
/// in it, a modal or popover stop the open overlay. Categories for <c>--category</c>: Screens, Overlays.
/// </remarks>
public static class RelayWalk
{
    public static bool IsRequested => LaunchArgs.Get("--walk", "CARBON_WALK_DIR") is not null;

    public static void AttachIfRequested(Window window, IServiceProvider services)
    {
        if (!IsRequested) return;
        LiveFeedTimer.Enabled = false;
        PageWalk.AttachIfRequested(window, new WalkApp("Relay", () => Stops(new RelaySession(services)),
            "Top-level screens stay attached after their first visit (the navigator's deck), so a second pass shows what showing one again costs; the detail screens are built again every time."));
    }

    static IReadOnlyList<WalkStop> Stops(RelaySession app)
    {
        var withFrame = false;
        var stops = new List<WalkStop>
        {
            // The first visit signs in: the app frame and the dashboard are built together.
            new("Screens", "Dashboard", Routes.Dashboard, async () =>
            {
                withFrame = !app.IsSignedIn;
                if (withFrame) app.SignIn();
                else await app.Navigator.NavigateAsync(Routes.Dashboard);
            }, () => app.Screen(Routes.Dashboard) is not { } dashboard ? null : withFrame ? app.Main : dashboard)
            {
                Before = () => Task.FromResult(app.ClosePanels()),
                Note = () => app.IsSignedIn ? null : "signs in: app frame and dashboard",
            },
        };

        WalkStop Screen(string title, string route, Func<object?>? parameter = null) =>
            new("Screens", title, route, () => app.Navigator.NavigateAsync(route, parameter?.Invoke()), () => app.Screen(route))
            {
                Before = async () =>
                {
                    await app.EnsureSignedInAsync();
                    app.ClosePanels();
                },
            };

        stops.Add(Screen("Issues", Routes.Issues));
        stops.Add(Screen("Issue", Routes.IssueDetail, () => app.DetailKey));
        stops.Add(Screen("Create issue", Routes.CreateIssue));
        stops.Add(Screen("Board", Routes.Board));
        stops.Add(Screen("Backlog", Routes.Backlog));
        stops.Add(Screen("Projects", Routes.Projects));
        stops.Add(Screen("Team", Routes.Team));
        stops.Add(Screen("Reports", Routes.Reports));
        stops.Add(Screen("Settings", Routes.Settings));

        WalkStop Panel(string title, ShellPanel panel) =>
            new("Overlays", title, "panel-" + panel.ToString().ToLowerInvariant(), () =>
            {
                app.Shell.ActivePanel = panel;
                return Task.CompletedTask;
            }, () => app.Shell.ActivePanel == panel ? app.HeaderPanel : null)
            {
                Before = app.EnsureSignedInAsync,
                After = () => Task.FromResult(app.ClosePanels()),
            };

        // An overlay opened on a screen: the walk goes to the screen first, unmeasured.
        WalkStop Overlay(string title, string name, string route, Action open, Action close) =>
            new("Overlays", title, name, () =>
            {
                open();
                return Task.CompletedTask;
            }, () => app.TopOverlay)
            {
                Before = async () =>
                {
                    await app.EnsureSignedInAsync();
                    app.ClosePanels();
                    await app.Navigator.NavigateAsync(route);
                },
                After = () =>
                {
                    close();
                    return Task.CompletedTask;
                },
            };

        stops.Add(Panel("Notifications panel", ShellPanel.Notifications));
        stops.Add(Panel("Switcher panel", ShellPanel.Switcher));
        stops.Add(Panel("Account panel", ShellPanel.Account));
        stops.Add(Panel("Assistant panel", ShellPanel.Assistant));
        stops.Add(Overlay("About modal", "about", Routes.Dashboard,
            () => app.Shell.ShowAboutCommand.Execute(null), () => app.Shell.IsAboutOpen = false));
        stops.Add(Overlay("Issues filter", "issues-filter", Routes.Issues,
            () => app.Get<IssuesViewModel>().IsFilterPanelOpen = true, () => app.Get<IssuesViewModel>().IsFilterPanelOpen = false));
        stops.Add(Overlay("Delete issues modal", "issues-delete", Routes.Issues, () =>
        {
            var issues = app.Get<IssuesViewModel>();
            if (issues.Rows.Count > 1) issues.Selected = issues.Rows.Take(2).ToList();
            issues.RequestDeleteSelectedCommand.Execute(null);
        }, () =>
        {
            var issues = app.Get<IssuesViewModel>();
            issues.CancelDeleteCommand.Execute(null);
            issues.Selected = [];
        }));
        stops.Add(Overlay("New project modal", "projects-new", Routes.Projects,
            () => app.Get<ProjectsViewModel>().NewProjectCommand.Execute(null), () => app.Get<ProjectsViewModel>().CancelCreateCommand.Execute(null)));
        return stops;
    }
}

/// <summary>Relay as the walk and drive modes see it: signing in, the navigator, the frame and its overlays.</summary>
sealed class RelaySession(IServiceProvider services)
{
    public T Get<T>() where T : notnull => services.GetRequiredService<T>();

    public Navigator Navigator => Get<Navigator>();

    public ShellViewModel Shell => Get<ShellViewModel>();

    public MainPage Main => Get<MainPage>();

    public bool IsSignedIn => Application.Current?.Windows.FirstOrDefault()?.Page is MainPage;

    /// <summary>The screen on show, once it is <paramref name="route"/>'s.</summary>
    public View? Screen(string route) => Navigator.CurrentRoute == route ? Navigator.CurrentView : null;

    /// <summary>The header panel (all four panels are in it, three of them hidden at a time).</summary>
    public CdsHeaderPanel? HeaderPanel => Main.FindByName<CdsHeaderPanel>("Panel");

    /// <summary>The topmost open overlay (a modal, popover or menu) with its frame.</summary>
    public Element? TopOverlay => CdsOverlayHost.Find(Main)?.TopOverlay is { IsOpen: true } top ? top.Content.Parent ?? top.Content : null;

    /// <summary>An open issue with a stack trace, so the detail screen shows every section.</summary>
    public string DetailKey => Get<IIssueService>().All.First(i => i.StackTrace is not null && i.IsOpen).Key;

    /// <summary>Signs in as the demo user and shows the app (on the dashboard the first time).</summary>
    public void SignIn()
    {
        _ = Get<IAuthService>().SignInAsync(LoginViewModel.DemoEmail, "walk", remember: false);
        Get<ISessionHost>().ShowApp();
    }

    public async Task EnsureSignedInAsync()
    {
        if (IsSignedIn) return;
        SignIn();
        for (var i = 0; i < 500 && Navigator.CurrentView is not VisualElement { IsLoaded: true }; i++) await Task.Delay(20);
    }

    public void ShowLogin() => Get<ISessionHost>().ShowLogin();

    /// <summary>Closes the header panels and the frame's modal; returns whether anything was open.</summary>
    public bool ClosePanels()
    {
        var open = Shell.ActivePanel != ShellPanel.None || Shell.IsAboutOpen;
        Shell.ActivePanel = ShellPanel.None;
        Shell.IsAboutOpen = false;
        return open;
    }
}
