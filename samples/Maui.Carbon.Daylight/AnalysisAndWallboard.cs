namespace Maui.Carbon.Daylight;

public partial class OperationsPage
{
    View Analysis()
    {
        var metric = Choice("Metric", ["Actual output", "Forecast", "Variance"]);
        var period = Choice("Time window", ["6 hours", "1 hour", "24 hours"]);
        var freeze = new CdsButton { Text = "Freeze time window", Kind = CdsButtonKind.Tertiary };
        var caption = Text("");
        var trend = Trend("Generation comparison");
        var bars = new CdsGroupedBarChart { Title = "Actual versus forecast (kW)", HeightRequest = 280 };
        var values = new CdsDataTable { Title = "Readings at end of window" };
        foreach (var key in new[] { "Site", "Actual", "Forecast" })
            values.Headers.Add(new() { Key = key, Header = key, ValueSelector = row => ((Dictionary<string, string>)row)[key] });
        void Draw()
        {
            int t = frozen ?? fleet.Minute;
            hours = period.SelectedIndex switch { 1 => 1, 2 => 24, _ => 6 };
            var sites = Selected();
            caption.Text = $"{fleet.Time(t):dd MMM HH:mm} · " + (sites.Length == 0 ? "Select sites in the directory" : ComparisonNames());
            freeze.Text = frozen.HasValue ? "Resume live readings" : "Freeze time window";
            var series = new List<CdsChartPoint>();
            foreach (var s in sites)
                for (int m = t - hours * 60; m <= t; m += 5)
                {
                    var r = fleet.Read(s, m);
                    double value = metric.SelectedIndex switch { 1 => r.Forecast, 2 => r.Actual - r.Forecast, _ => r.Actual };
                    series.Add(new(s.Name, fleet.Time(m), value));
                }
            trend.Data = series;
            bars.Data = sites.SelectMany(s =>
            {
                var r = fleet.Read(s, t);
                return new[] { new CdsChartPoint("Actual", s.Name, r.Actual), new CdsChartPoint("Forecast", s.Name, r.Forecast) };
            }).ToArray();
            values.ItemsSource = sites.Select(s =>
            {
                var r = fleet.Read(s, t);
                return new Dictionary<string, string> { ["Site"] = s.Name, ["Actual"] = $"{r.Actual:N0} kW", ["Forecast"] = $"{r.Forecast:N0} kW" };
            }).ToArray();
        }
        int[] drawnSites = [];
        refresh = () =>
        {
            if (!frozen.HasValue || !comparison.SetEquals(drawnSites))
            {
                Draw();
                drawnSites = comparison.ToArray();
            }
        };
        freeze.Command = new Command(() => { frozen = frozen.HasValue ? null : fleet.Minute; Draw(); });
        metric.SelectedItemChanged += (_, _) => Draw();
        period.SelectedItemChanged += (_, _) => Draw();
        Draw();
        return PageBody("Analysis studio", caption, Pair(Card("Analysis settings", Stack(metric, period, freeze,
            Button("Choose sites", () => Go(1)), Button("Draft handover", BeginReport))), Stack(trend, bars), .48), values);
    }

    View Wallboard()
    {
        var region = RegionPicker();
        var total = Text("", CdsTypeStyle.Heading06);
        var stamp = Text("");
        var feed = Text("");
        var meter = new CdsGaugeChart { Title = "Forecast attainment (%)", HeightRequest = 240 };
        var sparks = Portfolio.Regions.Select(r => new CdsSparklineChart { HeightRequest = 85 }).ToArray();
        var cards = Portfolio.Regions.Select((r, i) => Card(r, sparks[i])).ToArray();
        bool paused = false;
        var toggle = new CdsButton { Text = "Pause display", Kind = CdsButtonKind.Tertiary };
        void Draw()
        {
            var sites = Region(region);
            var points = sites.Select(s => fleet.Read(s, fleet.Minute)).ToArray();
            double actual = points.Sum(r => r.Actual), forecast = points.Sum(r => r.Forecast);
            total.Text = $"{actual / 1000:N1} MW";
            stamp.Text = $"{fleet.Time(fleet.Minute):ddd dd MMM · HH:mm}   ·   {sites.Length} sites";
            meter.Value = forecast == 0 ? 0 : actual * 100 / forecast;
            feed.Text = EventFeed(sites);
            for (int i = 0; i < 4; i++)
            {
                var group = sites.Where(s => s.Region == Portfolio.Regions[i]).ToArray();
                cards[i].IsVisible = group.Length > 0;
                if (group.Length > 0) sparks[i].Data = History(group, fleet.Minute, 1);
            }
        }
        toggle.Command = new Command(() => { paused = !paused; toggle.Text = paused ? "Resume display" : "Pause display"; if (!paused) Draw(); });
        region.SelectedItemChanged += (_, _) => { paused = false; toggle.Text = "Pause display"; Draw(); };
        refresh = () => { if (!paused) Draw(); };
        var body = PageBody("Live wallboard", Pair(region, Pair(toggle, Button("Exit wallboard", () => Go(0)))),
            Pair(Card("Generation now", Stack(total, stamp)), meter), Pair(cards[0], cards[1]), Pair(cards[2], cards[3]), Card("Event feed", feed));
        body.SetDynamicResource(BackgroundColorProperty, "CdsBackground");
        return body;
    }
}
