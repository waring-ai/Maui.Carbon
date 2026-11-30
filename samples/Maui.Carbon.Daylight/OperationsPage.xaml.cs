namespace Maui.Carbon.Daylight;

public partial class OperationsPage : ContentPage
{
    readonly Portfolio fleet = new();
    readonly Dictionary<int, View> pages = [];
    readonly HashSet<int> comparison = [0, 1];
    readonly List<CdsSideNavLink> links;
    readonly IDispatcherTimer clock;
    Action refresh = () => { };
    readonly Dictionary<int, Action> updates = [];
    Station site;
    int route;
    int hours = 6;
    int? frozen;

    public OperationsPage()
    {
        InitializeComponent();
        site = fleet.Sites[0];
        var morning = fleet.Snapshot([site, fleet.Sites[1]], 660, 6,
            "Morning checks complete. Watch the Atlantic arrays through the midday cloud front.");
        fleet.Reports.Add(morning with { Title = "Morning generation review" });
        links = [Nav0, Nav1, Nav2, Nav3, Nav4, Nav5, Nav6, Nav7, Nav8, Nav9, Nav10, Nav11];
        for (int i = 0; i < links.Count; i++)
        {
            int destination = i;
            links[i].Command = new Command(() => Go(destination));
        }
        ConfigureReports();
        ConfigureStressLab();
        clock = Dispatcher.CreateTimer();
        clock.Interval = TimeSpan.FromSeconds(1);
        clock.Tick += Tick;
        Go(0);
    }

    readonly System.Diagnostics.Stopwatch activeTime = new();

    public void Start()
    {
        activeTime.Start();
        clock.Start();
    }

    public void Stop()
    {
        clock.Stop();
        activeTime.Stop();
    }

    internal void ShowRoute(int route) => Go(route);

    void Go(int next)
    {
        route = next;
        if (!pages.TryGetValue(next, out var page))
        {
            refresh = () => { };
            page = next switch
            {
                0 => Overview(), 1 => DirectoryView(), 2 => Workspace(), 3 => Analysis(), 4 => Wallboard(), 5 => Reports(),
                6 => InverterMatrix(), 7 => TelemetryWall(), 8 => ArrayMosaic(), 9 => DispatchPlanner(), 10 => AlarmConsole(),
                _ => FrameworkTelemetry(),
            };
            pages[next] = page;
            updates[next] = refresh;
            if (next == 4) WallZone.Body = page;
            else Screens.Children.Add(page);
        }
        Modes.Active = next == 4 ? WallZone : AppShell;
        if (next != 4) Screens.Active = page;
        for (int i = 0; i < links.Count; i++) links[i].IsActive = next == i;
        Nav.IsExpanded = false;
        refresh = updates[next];
        refresh();
    }

    void Open(Station station)
    {
        site = station;
        if (pages.Remove(2, out var old))
        {
            Screens.Children.Remove(old);
            old.DisconnectHandlers();
            if (Inspector.Body is { } previousInspector)
            {
                Inspector.Body = null;
                previousInspector.DisconnectHandlers();
            }
            retiredScreens?.Add(new WeakReference<View>(old));
        }
        Go(2);
    }

    static CdsText Text(string value, CdsTypeStyle style = CdsTypeStyle.Body01) => new() { Text = value, TypeStyle = style };
    static CdsButton Button(string label, Action action) => new() { Text = label, Kind = CdsButtonKind.Tertiary, Command = new Command(action) };
    static VerticalStackLayout Stack(params View[] views)
    {
        var stack = new VerticalStackLayout { Spacing = 12 };
        foreach (var view in views) stack.Add(view);
        return stack;
    }
    static View PageBody(string name, params View[] views)
    {
        var body = Stack(Text(name, CdsTypeStyle.Heading04));
        body.Padding = 24;
        foreach (var view in views) body.Add(view);
        return new ScrollView { Content = body };
    }
    static CdsProductiveCard Card(string title, View body) => new() { Title = title, Body = body };
    static Grid Pair(View left, View right, double ratio = 1)
    {
        var grid = new Grid
        {
            ColumnSpacing = 16,
            RowSpacing = 16,
            ColumnDefinitions = [new(new(ratio, GridUnitType.Star)), new(GridLength.Star)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)]
        };
        grid.Add(left); grid.Add(right, 1);
        grid.SizeChanged += (_, _) =>
        {
            bool narrow = grid.Width < 720;
            Grid.SetColumnSpan(left, narrow ? 2 : 1);
            Grid.SetColumn(right, narrow ? 0 : 1);
            Grid.SetColumnSpan(right, narrow ? 2 : 1);
            Grid.SetRow(right, narrow ? 1 : 0);
        };
        return grid;
    }
    static CdsSelect Choice(string label, string[] items)
    {
        var picker = new CdsSelect { Label = label, ItemsSource = items, SelectedIndex = 0 };
        SemanticProperties.SetDescription(picker, label);
        return picker;
    }
    Station[] Region(CdsSelect filter) => fleet.Sites.Where(s => filter.SelectedIndex <= 0 || s.Region == (string?)filter.SelectedItem).ToArray();
    static CdsSelect RegionPicker() => Choice("Region", ["All regions", .. Portfolio.Regions]);
    CdsChartPoint[] History(IEnumerable<Station> sites, int end, int span, bool forecast = false, int? array = null, int? inverter = null)
    {
        var result = new List<CdsChartPoint>();
        var stations = sites.ToArray();
        for (int t = end - span * 60; t <= end; t += 5)
        {
            var readings = stations.Select(s => fleet.Read(s, t, array, inverter)).ToArray();
            result.Add(new("Actual", fleet.Time(t), readings.Sum(r => r.Actual)));
            if (forecast) result.Add(new("Forecast", fleet.Time(t), readings.Sum(r => r.Forecast)));
        }
        return result.ToArray();
    }
    static CdsLineChart Trend(string title) => new()
    {
        Title = title,
        HeightRequest = 310,
        BottomAxis = new() { ScaleType = CdsChartScaleType.Time },
        LeftAxis = new() { Title = "kW" }
    };
}
