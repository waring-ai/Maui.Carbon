namespace Maui.Carbon.Daylight;

public partial class App : Application
{
    public App() => InitializeComponent();
    protected override Window CreateWindow(IActivationState? state)
    {
        var page = new OperationsPage();
        var window = new Window(page) { Title = "Daylight Energy" };
        window.Created += (_, _) => page.Start();
        window.Resumed += (_, _) => page.Start();
        window.Stopped += (_, _) => page.Stop();
        window.Destroying += (_, _) => page.Stop();
        if (DeviceInfo.Idiom == DeviceIdiom.Desktop)
        {
            window.Width = 1440;
            window.Height = 900;
        }
        page.AttachExercise(window);
        // DAYLIGHT_ROUTE opens a screen at launch (0-11, in side-nav order), e.g. 7 for the telemetry wall.
        if (int.TryParse(Environment.GetEnvironmentVariable("DAYLIGHT_ROUTE"), out int route) && route is >= 0 and < 12)
            window.Created += (_, _) => page.Dispatcher.Dispatch(() => page.ShowRoute(route));
        return window;
    }
}
