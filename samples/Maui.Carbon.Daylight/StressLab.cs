using System.Collections.ObjectModel;
using System.Globalization;

namespace Maui.Carbon.Daylight;

/// <summary>Maps a bound value for a cell template; a null source maps through <c>default</c>.</summary>
sealed class ValueMap<TIn, TOut>(Func<TIn?, TOut> map) : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => map(value is TIn v ? v : default);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

// The stress lab: screens 6 to 11 and what runs behind every screen (the alarm feed, theme cycling, the meter).
public partial class OperationsPage
{
    static readonly CdsThemeName[] ThemeCycle = [CdsThemeName.G10, CdsThemeName.G100, CdsThemeName.White, CdsThemeName.G90];
    int themeIndex;
    readonly MeterTally carbonMeter = new(CdsMetrics.MeterName);
    readonly List<(DateTime At, MeterSeries[] Series)> meterHistory = [];
    readonly ObservableCollection<CdsNotificationsPanelItem> alarmFeed = [];
    readonly HashSet<string> announced = [];
    List<Alarm> activeAlarms = [];
    int unread;
    readonly List<(DateTime At, double Ms)> themeSwitches = [];

    void ConfigureStressLab()
    {
        ThemeAction.Command = new Command(CycleTheme);
        AlarmPanel.ItemsSource = alarmFeed;
        AlarmAction.Command = new Command(() =>
        {
            AlarmPanel.IsOpen = !AlarmPanel.IsOpen;
            if (AlarmPanel.IsOpen) { unread = 0; ShowBadge(); }
        });
        AlarmPanel.DismissAll += (_, _) => { alarmFeed.Clear(); unread = 0; ShowBadge(); };
        AlarmPanel.NotificationDismissed += (_, item) => alarmFeed.Remove(item);
        AlarmPanel.NotificationClicked += (_, item) =>
        {
            if (item.Id is not Alarm alarm) return;
            AlarmPanel.IsOpen = false;
            Open(alarm.Site);
        };
        activeAlarms = fleet.ActiveAlarms(fleet.Minute);
        foreach (var alarm in activeAlarms) announced.Add(alarm.Key);
    }

    internal void CycleTheme()
    {
        themeIndex = (themeIndex + 1) % ThemeCycle.Length;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        CdsThemeManager.SetTheme(ThemeCycle[themeIndex]);
        themeSwitches.Add((DateTime.Now, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        ThemeAction.Label = $"Switch theme (now {ThemeCycle[themeIndex]})";
    }

    static CdsNotificationKind Kind(AlarmSeverity severity) => severity switch
    {
        AlarmSeverity.Critical => CdsNotificationKind.Error,
        AlarmSeverity.Major => CdsNotificationKind.Warning,
        _ => CdsNotificationKind.Info,
    };

    // Every tick, whichever screen shows: new alarms reach the header panel, and the meter window rolls.
    void BackgroundTick()
    {
        activeAlarms = fleet.ActiveAlarms(fleet.Minute);
        int added = 0;
        foreach (var alarm in activeAlarms)
        {
            if (!announced.Add(alarm.Key)) continue;
            added++;
            alarmFeed.Insert(0, new CdsNotificationsPanelItem
            {
                Id = alarm,
                Kind = Kind(alarm.Severity),
                Title = $"{alarm.Message}: {alarm.Site.Name} {alarm.Equipment}",
                Description = $"{alarm.Severity} alarm raised at {fleet.Time(alarm.Since):HH:mm} station time.",
                Timestamp = DateTimeOffset.Now,
                IsUnread = true,
            });
            if (alarmFeed.Count > 250) alarmFeed.RemoveAt(alarmFeed.Count - 1);
        }
        if (!AlarmPanel.IsOpen) unread += added;
        ShowBadge();
        meterHistory.Add((DateTime.Now, carbonMeter.Window(reset: true)));
        if (meterHistory.Count > 120) meterHistory.RemoveAt(0);
    }

    void ShowBadge()
    {
        AlarmBadge.Count = unread;
        AlarmBadge.IsVisible = unread > 0;
        AlarmAction.Label = unread == 0 ? "Alarms" : $"Alarms, {unread} unread";
    }

    static T Span<T>(T view, int lg, int md = 8) where T : View
    {
        CdsGrid.SetSpanLg(view, lg);
        CdsGrid.SetSpanMd(view, md);
        CdsGrid.SetSpanSm(view, 4);
        view.Margin = new Thickness(0, 0, 0, 16);
        return view;
    }

    static CdsContentSwitcher Switcher(string label, params string[] options)
    {
        var switcher = new CdsContentSwitcher { Label = label, Size = CdsSize.Md };
        foreach (var option in options) switcher.Items.Add(new CdsSwitch { Text = option });
        return switcher;
    }

    static CdsToggle Toggle(string label, bool on = false) => new() { LabelText = label, LabelA = "Off", LabelB = "On", IsToggled = on };

    static HorizontalStackLayout Row(params View[] views)
    {
        var row = new HorizontalStackLayout { Spacing = 16 };
        foreach (var view in views) row.Add(view);
        return row;
    }

    // A screen without an outer scroll view, for a control that scrolls (and virtualizes) itself.
    static Grid FillBody(string name, View fill, params View[] above)
    {
        var grid = new Grid { Padding = 24, RowSpacing = 16 };
        grid.RowDefinitions.Add(new(GridLength.Auto));
        grid.Add(Text(name, CdsTypeStyle.Heading04));
        foreach (var view in above)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            grid.Add(view, 0, grid.RowDefinitions.Count - 1);
        }
        grid.RowDefinitions.Add(new(GridLength.Star));
        grid.Add(fill, 0, grid.RowDefinitions.Count - 1);
        // A self-scrolling table measures to its own default height; give it the rest of the screen instead.
        void Fit()
        {
            double height = grid.Height - fill.Y - grid.Padding.Bottom;
            if (fill.Y > 0 && height > 200 && Math.Abs(height - fill.HeightRequest) > 1) fill.HeightRequest = height;
        }
        grid.SizeChanged += (_, _) => Fit();
        fill.SizeChanged += (_, _) => Fit();
        return grid;
    }

    static CdsChartAxis TimeAxis() => new() { ScaleType = CdsChartScaleType.Time };
    static CdsChartAxis LabelsAxis(string? title = null) => new() { ScaleType = CdsChartScaleType.Labels, Title = title };
    static CdsChartAxis ValueAxis(string title) => new() { Title = title };
}
