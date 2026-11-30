using System.Diagnostics;

namespace Maui.Carbon.Daylight;

// Screen 7: every chart family on one scrolling wall, all fed from the live simulation at the chosen cadence.
public partial class OperationsPage
{
    static string? countriesJson;

    static async Task<string> Countries()
    {
        if (countriesJson is not null) return countriesJson;
        using var reader = new StreamReader(await FileSystem.OpenAppPackageFileAsync("countries.json"));
        return countriesJson = await reader.ReadToEndAsync();
    }

    static void LoadMap(CdsThematicChart map) => map.Loaded += async (_, _) => map.GeoData ??= await Countries();

    static readonly string[] HostCountries = ["Portugal", "Italy", "United States of America", "Australia"];
    static readonly (string Region, string From, double FromLon, double FromLat, string To, double ToLon, double ToLat, double Share)[] Interconnectors =
    [
        ("Atlantic", "Portugal", -8.6, 39.6, "Spain", -3.7, 40.4, .5), ("Atlantic", "Portugal", -8.6, 39.6, "Morocco", -6.8, 32, .2),
        ("Mediterranean", "Italy", 12.5, 42.8, "France", 2.3, 46.6, .4), ("Mediterranean", "Italy", 12.5, 42.8, "Greece", 22, 39, .25),
        ("Pacific", "California", -119.4, 36.8, "Mexico", -102, 23.6, .3), ("Southern", "New South Wales", 146, -33, "Victoria", 144.3, -37, .45),
    ];

    View TelemetryWall()
    {
        var cadence = Switcher("Chart refresh", "Every second", "Every 5 seconds", "Paused");
        var skeletons = Toggle("Show loading skeletons");
        var summary = Text("");
        var charts = new List<CdsChart>();
        T Chart<T>(T chart, int lg, int md = 8, double height = 320) where T : CdsChart
        {
            if (height > 0) chart.HeightRequest = height;
            charts.Add(Span(chart, lg, md));
            return chart;
        }
        var area = Chart(new CdsAreaChart { Title = "Portfolio output, last 24 hours (kW)", BottomAxis = TimeAxis(), LeftAxis = ValueAxis("kW") }, 8);
        var stackedArea = Chart(new CdsStackedAreaChart { Title = "Output by region, last 12 hours (kW)", BottomAxis = TimeAxis(), LeftAxis = ValueAxis("kW") }, 8);
        var lines = Chart(new CdsLineChart { Title = "Output by site, last 6 hours (kW)", BottomAxis = TimeAxis(), LeftAxis = ValueAxis("kW") }, 16, 8, 460);
        var bars = Chart(new CdsSimpleBarChart { Title = "Output by site now (kW)", BottomAxis = LabelsAxis(), LeftAxis = ValueAxis("kW") }, 16, 8, 360);
        var stackedBars = Chart(new CdsStackedBarChart { Title = "Energy by region per hour (MWh)", BottomAxis = LabelsAxis(), LeftAxis = ValueAxis("MWh") }, 8);
        var grouped = Chart(new CdsGroupedBarChart { Title = "Actual and forecast by region (MW)", BottomAxis = LabelsAxis(), LeftAxis = ValueAxis("MW") }, 8);
        var heat = Chart(new CdsHeatmapChart { Title = "Output by site and hour (kW)" }, 16, 8, 860);
        var scatter = Chart(new CdsScatterChart
        {
            Title = "Array output against mean cabinet temperature",
            BottomAxis = new() { ScaleType = CdsChartScaleType.Linear, Title = "Mean cabinet temperature (°C)" },
            LeftAxis = ValueAxis("Array output (kW)"),
        }, 8);
        var bubbles = Chart(new CdsBubbleChart
        {
            Title = "Sites by capacity, output and active alarms",
            BottomAxis = new() { ScaleType = CdsChartScaleType.Linear, Title = "Capacity (kW)" },
            LeftAxis = ValueAxis("Output (kW)"),
        }, 8);
        var histogram = Chart(new CdsHistogramChart { Title = "Inverter load distribution (% of rating)", Bins = 20, RangeLabel = "Load (%)" }, 8);
        var boxes = Chart(new CdsBoxplotChart { Title = "Inverter output by region (kW)", BottomAxis = LabelsAxis(), LeftAxis = ValueAxis("kW") }, 8);
        var radar = Chart(new CdsRadarChart { Title = "Regional profile (score 0-100)" }, 6, 8, 360);
        var donut = Chart(new CdsDonutChart { Title = "Active alarms by severity", CenterLabel = "Alarms" }, 5, 4, 360);
        var pie = Chart(new CdsPieChart { Title = "Installed capacity by region (MW)" }, 5, 4, 360);
        var lollipop = Chart(new CdsLollipopChart { Title = "Largest shortfall against forecast (kW)", BottomAxis = LabelsAxis(), LeftAxis = ValueAxis("kW") }, 8);
        var combo = Chart(new CdsComboChart
        {
            Title = "Portfolio energy per hour and forecast attainment",
            BottomAxis = LabelsAxis(),
            LeftAxis = ValueAxis("Energy (MWh)"),
            RightAxis = new() { Title = "Attainment (%)", CorrespondingDatasets = ["Attainment"] },
        }, 8);
        combo.ChartTypes.Add(new CdsComboChartType { Graph = CdsComboChartGraph.SimpleBar, CorrespondingDatasets = ["Energy"] });
        combo.ChartTypes.Add(new CdsComboChartType { Graph = CdsComboChartGraph.Line, CorrespondingDatasets = ["Attainment"] });
        var meter = Chart(new CdsMeterChart { Title = "Portfolio output by region", IsProportional = true, Unit = "MW" }, 8, 8, 0);
        var bullet = Chart(new CdsBulletChart { Title = "Forecast attainment by region (%)", BottomAxis = ValueAxis("% of forecast") }, 8, 8, 260);
        var gauges = Portfolio.Regions.Select(r => Chart(new CdsGaugeChart { Title = $"{r} attainment (%)" }, 4, 4, 220)).ToArray();
        var treemap = Chart(new CdsTreemapChart { Title = "Installed capacity by region and site (kW)" }, 8, 8, 420);
        var pack = Chart(new CdsCirclePackChart { Title = "Array output by region, site and array (kW)" }, 8, 8, 420);
        var alluvial = Chart(new CdsAlluvialChart { Title = "Output by region, equipment condition and destination (MW)", Units = "MW" }, 8, 8, 420);
        var network = Chart(new CdsNetworkDiagram { Title = "Collector network and substations" }, 8, 8, 420);
        var parallel = Chart(new CdsParallelCoordinatesChart { Title = "Sites across capacity, output, attainment, temperature and alarms" }, 16, 8, 420);
        foreach (var (key, title) in new[] { ("capacity", "Capacity (kW)"), ("output", "Output (kW)"), ("attainment", "Attainment (%)"), ("temperature", "Mean cabinet (°C)"), ("alarms", "Active alarms") })
            parallel.Dimensions.Add(new CdsParallelDimension(key, title));
        var words = Chart(new CdsWordCloudChart { Title = "Active alarm messages by severity", WordLabel = "Message", ValueLabel = "Inverters" }, 8, 8, 360);
        var tree = Chart(new CdsTreeChart { Title = "Equipment hierarchy of the open site" }, 8, 8, 360);
        var choropleth = Chart(new CdsChoroplethChart { Title = "Output by host country (MW)", ColorLegendTitle = "MW" }, 8, 8, 400);
        var connections = Chart(new CdsConnectionMap { Title = "Interconnector exports (MW)", ValueLabel = "MW" }, 8, 8, 400);
        LoadMap(choropleth);
        LoadMap(connections);

        Station? treeSite = null;
        int ticks = 0;
        void Draw()
        {
            long start = Stopwatch.GetTimestamp();
            int now = fleet.Minute;
            var sites = fleet.Sites;
            var reads = sites.Select(s => fleet.Read(s, now)).ToArray();
            var regions = Portfolio.Regions.Select(r => sites.Where(s => s.Region == r).ToArray()).ToArray();
            double Sum(IEnumerable<Station> group, int t, bool forecast = false) => group.Sum(s => forecast ? fleet.Read(s, t).Forecast : fleet.Read(s, t).Actual);

            // Per inverter, once: the histogram, box plot, scatter, alluvial and radar all read from these.
            var inverterLoad = new List<CdsChartPoint>(3072);
            var inverterOutput = new List<CdsChartPoint>(3072);
            var arrays = new List<CdsChartPoint>(384);
            var condition = new Dictionary<(string Region, string Condition), double>();
            var temperatures = new double[sites.Length];
            foreach (var s in sites)
                for (int a = 0; a < 8; a++)
                {
                    double arrayTemp = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        var r = fleet.Read(s, now, a, i);
                        double temp = fleet.Temperature(s, a, i, now);
                        arrayTemp += temp / 8;
                        inverterLoad.Add(new CdsChartPoint { Group = "Inverters", Value = r.Actual / (s.Capacity / 64d) * 100 });
                        inverterOutput.Add(new CdsChartPoint { Group = s.Region, Key = s.Region, Value = r.Actual });
                        var alarm = fleet.AlarmAt(s, a, i, now);
                        string state = alarm is null ? "Nominal" : alarm.Message == "Output derated" ? "Derated" : "Alarming";
                        condition[(s.Region, state)] = condition.GetValueOrDefault((s.Region, state)) + r.Actual / 1000;
                    }
                    temperatures[s.Id] += arrayTemp / 8;
                    arrays.Add(new CdsChartPoint(s.Region, arrayTemp, fleet.Read(s, now, a).Actual));
                }
            int AlarmsAt(Station s) => activeAlarms.Count(x => x.Site == s);

            area.Data = History(sites, now, 24);
            var stacked = new List<CdsChartPoint>();
            for (int t = now - 720; t <= now; t += 10)
                for (int r = 0; r < 4; r++) stacked.Add(new(Portfolio.Regions[r], fleet.Time(t), Sum(regions[r], t)));
            stackedArea.Data = stacked;
            var perSite = new List<CdsChartPoint>(48 * 73);
            foreach (var s in sites)
                for (int t = now - 360; t <= now; t += 5) perSite.Add(new(s.Name, fleet.Time(t), fleet.Read(s, t).Actual));
            lines.Data = perSite;
            bars.Data = sites.Select((s, i) => new CdsChartPoint(s.Region, s.Name, reads[i].Actual)).ToArray();
            var hourly = new List<CdsChartPoint>();
            var comboPoints = new List<CdsChartPoint>();
            for (int h = 11; h >= 0; h--)
            {
                int end = now - h * 60;
                string key = fleet.Time(end).ToString("HH:mm");
                double total = 0, forecast = 0;
                for (int r = 0; r < 4; r++)
                {
                    double energy = 0;
                    for (int m = end - 55; m <= end; m += 5) energy += Sum(regions[r], m) / 12 / 1000;
                    total += energy;
                    hourly.Add(new(Portfolio.Regions[r], key, Math.Round(energy, 2)));
                }
                for (int m = end - 55; m <= end; m += 5) forecast += Sum(sites, m, forecast: true) / 12 / 1000;
                comboPoints.Add(new("Energy", key, Math.Round(total, 2)));
                comboPoints.Add(new("Attainment", key, forecast == 0 ? 0 : Math.Round(total * 100 / forecast, 1)));
            }
            stackedBars.Data = hourly;
            combo.Data = comboPoints;
            grouped.Data = regions.SelectMany((g, r) => new[]
            {
                new CdsChartPoint("Actual", Portfolio.Regions[r], Sum(g, now) / 1000),
                new CdsChartPoint("Forecast", Portfolio.Regions[r], Sum(g, now, true) / 1000),
            }).ToArray();
            var cells = new List<CdsChartPoint>(48 * 12);
            foreach (var s in sites)
                for (int h = 11; h >= 0; h--)
                {
                    int t = now - h * 60;
                    cells.Add(new(s.Name, fleet.Time(t).ToString("HH:mm"), Math.Round(fleet.Read(s, t).Actual)));
                }
            heat.Data = cells;
            scatter.Data = arrays;
            bubbles.Data = sites.Select((s, i) => new CdsChartPoint(s.Region, s.Capacity, reads[i].Actual) { Size = AlarmsAt(s) + 1 }).ToArray();
            histogram.Data = inverterLoad;
            boxes.Data = inverterOutput;
            radar.Data = regions.SelectMany((g, r) =>
            {
                double actual = Sum(g, now), forecast = Sum(g, now, true), capacity = g.Sum(s => s.Capacity);
                int alarms = activeAlarms.Count(x => x.Site.Region == Portfolio.Regions[r]);
                double temp = g.Average(s => temperatures[s.Id]);
                return new[]
                {
                    new CdsChartPoint(Portfolio.Regions[r], "Attainment", forecast == 0 ? 0 : Math.Min(100, actual * 100 / forecast)),
                    new CdsChartPoint(Portfolio.Regions[r], "Utilisation", actual * 100 / capacity),
                    new CdsChartPoint(Portfolio.Regions[r], "Availability", Math.Max(0, 100 - alarms * 100d / 768 * 10)),
                    new CdsChartPoint(Portfolio.Regions[r], "Cooling margin", Math.Clamp(100 - (temp - 20) * 2.5, 0, 100)),
                    new CdsChartPoint(Portfolio.Regions[r], "Efficiency", g.Average(s => fleet.Efficiency(s, 0, 1, now))),
                };
            }).ToArray();
            donut.Data = Enum.GetValues<AlarmSeverity>().Select(v => new CdsChartPoint(v.ToString(), v.ToString(), activeAlarms.Count(x => x.Severity == v))).ToArray();
            donut.CenterNumber = activeAlarms.Count;
            pie.Data = regions.Select((g, r) => new CdsChartPoint(Portfolio.Regions[r], Portfolio.Regions[r], g.Sum(s => s.Capacity) / 1000d)).ToArray();
            lollipop.Data = sites.Select((s, i) => (s, gap: reads[i].Forecast - reads[i].Actual)).OrderByDescending(x => x.gap).Take(12)
                .Select(x => new CdsChartPoint("Shortfall", x.s.Name, Math.Round(x.gap))).ToArray();
            meter.Total = Math.Round(sites.Sum(s => s.Capacity) / 1000d, 1);
            meter.Data = regions.Select((g, r) => new CdsChartPoint { Group = Portfolio.Regions[r], Value = Math.Round(Sum(g, now) / 1000, 2) }).ToArray();
            bullet.Data = regions.Select((g, r) =>
            {
                double forecast = Sum(g, now, true);
                return new CdsBulletChartItem(Portfolio.Regions[r], "Now", forecast == 0 ? 0 : Math.Round(Sum(g, now) * 100 / forecast, 1), 95, 70, 90, 110);
            }).ToArray();
            for (int r = 0; r < 4; r++)
            {
                double forecast = Sum(regions[r], now, true), value = forecast == 0 ? 0 : Math.Round(Sum(regions[r], now) * 100 / forecast, 1);
                gauges[r].Value = Math.Min(100, value);
                gauges[r].Status = value >= 90 ? CdsChartStatus.Success : value >= 75 ? CdsChartStatus.Warning : CdsChartStatus.Danger;
            }
            treemap.Data = regions.Select((g, r) => new CdsChartNode(Portfolio.Regions[r], g.Select(s => new CdsChartNode(s.Name, s.Capacity)).ToArray())).ToArray();
            pack.Data = regions.Select((g, r) => new CdsChartNode(Portfolio.Regions[r], g.Select(s =>
                new CdsChartNode(s.Name, Enumerable.Range(0, 8).Select(a => new CdsChartNode($"A{a + 1}", Math.Round(fleet.Read(s, now, a).Actual))).ToArray())).ToArray())).ToArray();
            if (treeSite != site)
            {
                treeSite = site;
                tree.RootTitle = site.Name;
                tree.Title = $"Equipment hierarchy of {site.Name}";
                tree.Data = Enumerable.Range(0, 8).Select(a => new CdsChartNode($"Array {a + 1}",
                    Enumerable.Range(0, 8).Select(i => new CdsChartNode($"A{a + 1}.{i + 1}", 1)).ToArray())).ToArray();
            }
            double export = .78 + .08 * Math.Sin(now / 90d), storage = .18 - .06 * Math.Sin(now / 90d);
            var links = new List<CdsAlluvialLink>();
            foreach (var ((region, state), mw) in condition)
                if (mw > .001) links.Add(new(region, state, Math.Round(mw, 3)));
            foreach (var state in new[] { "Nominal", "Alarming", "Derated" })
            {
                double mw = condition.Where(c => c.Key.Condition == state).Sum(c => c.Value);
                if (mw <= .001) continue;
                links.Add(new(state, "Grid export", Math.Round(mw * export, 3)));
                links.Add(new(state, "Battery storage", Math.Round(mw * storage, 3)));
                links.Add(new(state, "Curtailed", Math.Round(mw * (1 - export - storage), 3)));
            }
            alluvial.Nodes ??= [.. Portfolio.Regions.Select(r => new CdsAlluvialNode(r, "Region")),
                new("Nominal", "Condition"), new("Alarming", "Condition"), new("Derated", "Condition"),
                new("Grid export", "Destination"), new("Battery storage", "Destination"), new("Curtailed", "Destination")];
            alluvial.Data = links;
            var nodes = new List<CdsNetworkNode> { new("grid", 520, 40, "Transmission grid", $"{reads.Sum(r => r.Actual) / 1000:N1} MW") };
            var edges = new List<CdsNetworkEdge>();
            for (int r = 0; r < 4; r++)
            {
                int alarms = activeAlarms.Count(x => x.Site.Region == Portfolio.Regions[r] && x.Severity == AlarmSeverity.Critical);
                double x = 130 + 260 * r;
                nodes.Add(new($"sub{r}", x, 190, $"{Portfolio.Regions[r]} substation", $"{Sum(regions[r], now) / 1000:N1} MW")
                {
                    Label = alarms == 0 ? "Nominal" : $"{alarms} critical alarms",
                    Color = alarms == 0 ? CdsColorKeys.SupportSuccess : CdsColorKeys.SupportError,
                });
                edges.Add(new($"sub{r}", "grid", CdsNetworkEdgePath.Elbow, CdsNetworkMarker.ArrowRight));
                for (int c = 0; c < 3; c++)
                {
                    var group = regions[r].Skip(c * 4).Take(4).ToArray();
                    nodes.Add(new($"col{r}{c}", x - 80 + 80 * c, 340, $"C{c + 1}")
                    {
                        Kind = CdsNetworkNodeKind.Shape, Shape = CdsNetworkNodeShape.Circle, Size = 48, Icon = CdsIconName.VirtualMachine,
                        Label = $"{Sum(group, now) / 1000:N1} MW",
                    });
                    edges.Add(new($"col{r}{c}", $"sub{r}"));
                }
            }
            network.Edges = edges;
            network.Data = nodes;
            parallel.Data = sites.Select((s, i) => new CdsParallelRecord(s.Name, s.Region,
                ("capacity", s.Capacity), ("output", Math.Round(reads[i].Actual)),
                ("attainment", reads[i].Forecast == 0 ? 0 : Math.Round(reads[i].Actual * 100 / reads[i].Forecast, 1)),
                ("temperature", Math.Round(temperatures[s.Id], 1)), ("alarms", AlarmsAt(s)))).ToArray();
            words.Data = activeAlarms.GroupBy(a => (a.Severity, a.Message))
                .Select(g => new CdsChartPoint(g.Key.Severity.ToString(), g.Key.Message, g.Count())).ToArray();
            choropleth.Data = regions.Select((g, r) => new CdsChartPoint { Key = HostCountries[r], Value = Math.Round(Sum(g, now) / 1000, 2) }).ToArray();
            connections.Data = Interconnectors.Select(c => new CdsGeoConnection(c.Region, c.From, c.To, c.FromLon, c.FromLat, c.ToLon, c.ToLat,
                Math.Round(Sum(regions[Array.IndexOf(Portfolio.Regions, c.Region)], now) / 1000 * c.Share, 2))).ToArray();

            int points = charts.Sum(c => c.Data is System.Collections.ICollection list ? list.Count : 0);
            summary.Text = $"{charts.Count} charts · {points:N0} data points · data built in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:N1} ms · " +
                $"{fleet.Time(now):HH:mm} station time";
        }
        cadence.SelectionChanged += (_, _) => { if (cadence.SelectedIndex < 2) Draw(); };
        skeletons.Toggled += (_, _) => { foreach (var chart in charts) chart.IsLoading = skeletons.IsToggled; };
        refresh = () =>
        {
            ticks++;
            if (cadence.SelectedIndex == 2 || (cadence.SelectedIndex == 1 && ticks % 5 != 0)) return;
            Draw();
        };
        Draw();
        var wall = new CdsGrid();
        foreach (var chart in charts) wall.Add(chart);
        return PageBody("Telemetry wall", Row(cadence, skeletons), summary, wall);
    }
}
