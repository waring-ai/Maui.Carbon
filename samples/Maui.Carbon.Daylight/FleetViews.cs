namespace Maui.Carbon.Daylight;

public partial class OperationsPage
{
    View Overview()
    {
        var regions = RegionPicker();
        var power = Text("", CdsTypeStyle.Heading05);
        var status = Text("");
        var variance = Text("", CdsTypeStyle.Heading04);
        var capacity = Text("", CdsTypeStyle.Heading04);
        var trend = Trend("Portfolio production");
        var map = new CdsProportionalSymbolMap { Title = "Regional output (MW)", HeightRequest = 310 };
        map.Loaded += async (_, _) =>
        {
            if (map.GeoData != null) return;
            using var reader = new StreamReader(await FileSystem.OpenAppPackageFileAsync("countries.json"));
            map.GeoData = await reader.ReadToEndAsync();
        };
        var ranked = Stack();
        var linksToSites = Enumerable.Range(0, 4).Select(_ => new CdsButton { Kind = CdsButtonKind.Ghost }).ToArray();
        foreach (var link in linksToSites) ranked.Add(link);
        var events = Text("");
        void Draw()
        {
            var sites = Region(regions);
            double actual = sites.Sum(s => fleet.Read(s, fleet.Minute).Actual);
            capacity.Text = $"{sites.Sum(s => s.Capacity) / 1000d:N1} MW";
            variance.Text = $"{(actual - sites.Sum(s => fleet.Read(s, fleet.Minute).Forecast)) / 1000:N1} MW";
            power.Text = $"{actual / 1000:N1} MW";
            status.Text = $"{sites.Length} sites   ·   {fleet.Time(fleet.Minute):ddd HH:mm} station time";
            trend.Data = History(sites, fleet.Minute, 6, true);
            double[] lon = [-9, 14, -120, 148], lat = [39, 38, 36, -34];
            map.Data = sites.GroupBy(s => s.Region).Select(g =>
            {
                int i = Array.IndexOf(Portfolio.Regions, g.Key);
                return new CdsGeoPoint("Generation", g.Key, lon[i], lat[i], g.Sum(s => fleet.Read(s, fleet.Minute).Actual) / 1000);
            }).ToArray();
            var worst = sites.OrderBy(s => fleet.Read(s, fleet.Minute).Actual / s.Capacity).Take(4).ToArray();
            for (int i = 0; i < worst.Length; i++)
            {
                var s = worst[i];
                linksToSites[i].Text = $"{s.Name}   ·   {fleet.Read(s, fleet.Minute).Actual:N0} kW";
                linksToSites[i].Command = new Command(() => Open(s));
            }
            events.Text = EventFeed(sites);
        }
        refresh = Draw;
        regions.SelectedItemChanged += (_, _) => Draw();
        return PageBody("Fleet overview", regions, Pair(Card("Power now", Stack(power, status)), Pair(Card("Forecast variance", variance), Card("Installed capacity", capacity))), Pair(trend, map, 1.45),
            Pair(Card("Lowest output per installed kW", ranked), Card("Equipment events", events)));
    }

    string EventFeed(IEnumerable<Station> sites) => string.Join("\n", sites
        .SelectMany(s => fleet.RecentEvents(s, fleet.Minute).Take(1)).Take(6));

    View DirectoryView()
    {
        var region = RegionPicker();
        var condition = Choice("Equipment condition", ["Any condition", "Derated", "Nominal"]);
        var search = new CdsSearch { Label = "Search sites", Placeholder = "Find a site" };
        var table = new CdsDataTable { Title = "Solar sites", IsSortable = true, UseZebraStyles = true };
        void Column(string label, Func<SiteRow, object?> get) =>
            table.Headers.Add(new() { Key = label, Header = label, ValueSelector = row => get((SiteRow)row) });
        Column("Site", r => r.Station.Name);
        Column("Capacity kW", r => r.Station.Capacity);
        Column("Output kW", r => r.Power);
        Column("Gap kW", r => r.Gap);
        Column("Condition", r => r.Condition);
        table.Headers[0].CellTemplate = new DataTemplate(() =>
        {
            var link = new CdsLink();
            link.SetBinding(CdsLink.TextProperty, static (SiteRow row) => row.Station.Name);
            link.Clicked += (_, _) => Open(((SiteRow)link.BindingContext).Station);
            return link;
        });
        table.Headers[2].CellTemplate = new DataTemplate(() =>
        {
            var text = Text("");
            text.SetBinding(Label.TextProperty, static (SiteRow row) => row.Power, stringFormat: "{0:N0}");
            return text;
        });
        table.Headers[3].CellTemplate = new DataTemplate(() =>
        {
            var text = Text("");
            text.SetBinding(Label.TextProperty, static (SiteRow row) => row.Gap, stringFormat: "{0:N0}");
            return text;
        });
        table.Headers[4].CellTemplate = new DataTemplate(() =>
        {
            var text = Text("");
            text.SetBinding(Label.TextProperty, static (SiteRow row) => row.Condition);
            return text;
        });
        var directory = fleet.Sites.Select(s => new SiteRow(s)).ToArray();
        SiteRow[] visible = [];
        var selection = Text("");
        table.RowActions.Add(new() { Label = "Open workspace", Command = new Command<SiteRow>(r => Open(r.Station)) });
        table.RowActions.Add(new()
        {
            Label = "Toggle comparison",
            Command = new Command<SiteRow>(r =>
        {
            if (!comparison.Remove(r.Station.Id) && comparison.Count < 4) comparison.Add(r.Station.Id);
            selection.Text = ComparisonNames();
        })
        });
        int page = 0;
        var count = Text("");
        var prev = new CdsButton { Text = "Previous", Kind = CdsButtonKind.Tertiary };
        var next = new CdsButton { Text = "Next", Kind = CdsButtonKind.Tertiary };
        prev.Command = new Command(() => { page--; Load(); });
        next.Command = new Command(() => { page++; Load(); });
        void Load()
        {
            foreach (var row in directory) row.Update(fleet);
            var rows = directory.Where(r => region.SelectedIndex == 0 || r.Station.Region == (string?)region.SelectedItem)
                .Where(r => r.Station.Name.Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase))
                .Where(r => condition.SelectedIndex == 0 || r.Condition == (string?)condition.SelectedItem).ToArray();
            var column = table.Headers.FirstOrDefault(h => h.Key == table.SortKey);
            if (column?.ValueSelector is { } selector && table.SortDirection != CdsSortDirection.None)
                rows = (table.SortDirection == CdsSortDirection.Ascending
                    ? rows.OrderBy(row => selector(row)) : rows.OrderByDescending(row => selector(row))).ToArray();
            page = Math.Clamp(page, 0, Math.Max(0, (rows.Length - 1) / 12));
            visible = rows.Skip(page * 12).Take(12).ToArray();
            table.ItemsSource = visible;
            prev.IsEnabled = page > 0;
            next.IsEnabled = (page + 1) * 12 < rows.Length;
            count.Text = rows.Length == 0 ? "No matching sites. Clear search or filters." : $"{rows.Length} sites · Page {page + 1} of {(rows.Length + 11) / 12} · Live readings";
        }
        table.SortChanged += (_, _) => { page = 0; Load(); };
        search.TextChanged += (_, _) => { page = 0; Load(); };
        region.SelectedItemChanged += (_, _) => { page = 0; Load(); };
        condition.SelectedItemChanged += (_, _) => { page = 0; Load(); };
        refresh = () =>
        {
            foreach (var row in visible) row.Update(fleet);
            selection.Text = ComparisonNames();
        };
        Load();
        selection.Text = ComparisonNames();
        return PageBody("Site directory", search, Pair(region, condition), table, count, Pair(prev, next), selection,
            Pair(Button("Reapply sort and filters", Load), Button("Open analysis", () => Go(3))));
    }
    string ComparisonNames() => "Comparison · " + string.Join(", ", Selected().Select(s => s.Name));
    Station[] Selected() => fleet.Sites.Where(s => comparison.Contains(s.Id)).ToArray();
}
