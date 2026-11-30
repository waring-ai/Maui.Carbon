namespace Maui.Carbon.Daylight;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() =>
        MauiApp.CreateBuilder().UseMauiApp<App>().UseCarbon().Build();
}
