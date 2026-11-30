using System.Diagnostics;

namespace Maui.Carbon.Daylight;

// Screen 8: hundreds of live tiles (indicators, progress bars and optional sparklines) laid out on the 2x grid,
// optionally in a different theme zone per region, rebuilt whenever the density changes.
public partial class OperationsPage
{
    static readonly CdsThemeName[] RegionThemes = [CdsThemeName.White, CdsThemeName.G10, CdsThemeName.G90, CdsThemeName.G100];

    sealed class MosaicTile(Station site, int? array, CdsShapeIndicator state, CdsProgressBar load, CdsSparklineChart? trend)
    {
        public Station Site { get; } = site;
        public int? Array { get; } = array;
        public CdsShapeIndicator State { get; } = state;
        public CdsProgressBar Load { get; } = load;
        public CdsSparklineChart? Trend { get; } = trend;
    }

    View ArrayMosaic()
    {
        var density = Switcher("Tile density", "48 sites", "384 arrays", "384 arrays with trends");
        var zones = Toggle("Theme zone per region");
        var cycle = new CdsButton { Text = "Cycle app theme", Kind = CdsButtonKind.Tertiary, Command = new Command(CycleTheme) };
        var summary = Text("");
        var host = new ContentView();
        var tiles = new List<MosaicTile>();

        View Tile(Station s, int? array, bool trend)
        {
            var state = new CdsShapeIndicator();
            var load = new CdsProgressBar { Label = "Load", Max = 100, Size = CdsProgressBarSize.Small };
            var chart = trend ? new CdsSparklineChart { HeightRequest = 48, Type = CdsSparklineType.Area } : null;
            tiles.Add(new(s, array, state, load, chart));
            var body = Stack(Text(array is { } a ? $"{s.Name} · Array {a + 1}" : s.Name, CdsTypeStyle.HeadingCompact01), state, load);
            body.Spacing = 8;
            if (chart is not null) body.Add(chart);
            var tile = new CdsClickableTile { Body = body, AccessibleName = $"Open {s.Name}", Command = new Command(() => Open(s)) };
            CdsGrid.SetSpanLg(tile, array is null ? 4 : 2);
            CdsGrid.SetSpanMd(tile, array is null ? 4 : 2);
            CdsGrid.SetSpanSm(tile, 2);
            tile.Margin = new Thickness(0, 0, 0, 1);
            return tile;
        }

        void Build()
        {
            long start = Stopwatch.GetTimestamp();
            if (host.Content is { } old)
            {
                host.Content = null;
                old.DisconnectHandlers();
            }
            tiles.Clear();
            var sections = Stack();
            sections.Spacing = 32;
            for (int r = 0; r < Portfolio.Regions.Length; r++)
            {
                var grid = new CdsGrid { Mode = CdsGridMode.Condensed };
                foreach (var s in fleet.Sites.Where(s => s.Region == Portfolio.Regions[r]))
                {
                    if (density.SelectedIndex == 0) grid.Add(Tile(s, null, false));
                    else for (int a = 0; a < 8; a++) grid.Add(Tile(s, a, density.SelectedIndex == 2));
                }
                var section = Stack(Text($"{Portfolio.Regions[r]} region", CdsTypeStyle.Heading03), grid);
                if (zones.IsToggled)
                {
                    section.Padding = 16;
                    section.SetDynamicResource(BackgroundColorProperty, "CdsBackground");
                    sections.Add(new CdsTheme { Theme = RegionThemes[r], Body = new CdsLayer { Body = section } });
                }
                else sections.Add(section);
            }
            host.Content = sections;
            Draw();
            summary.Text = $"{tiles.Count} tiles · {tiles.Count(t => t.Trend is not null)} sparklines · built in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:N0} ms";
        }

        void Draw()
        {
            int now = fleet.Minute;
            foreach (var tile in tiles)
            {
                var s = tile.Site;
                var reading = fleet.Read(s, now, tile.Array);
                double rating = s.Capacity / (tile.Array is null ? 1d : 8d);
                var alarms = activeAlarms.Where(x => x.Site == s && (tile.Array is null || x.Array == tile.Array)).ToArray();
                var worst = alarms.Length == 0 ? (AlarmSeverity?)null : alarms.Min(x => x.Severity);
                (tile.State.Kind, tile.State.Label) = worst switch
                {
                    AlarmSeverity.Critical => (CdsShapeIndicatorKind.Critical, $"{alarms.Length} alarms, critical"),
                    AlarmSeverity.Major => (CdsShapeIndicatorKind.High, $"{alarms.Length} alarms, major"),
                    AlarmSeverity.Minor => (CdsShapeIndicatorKind.Low, $"{alarms.Length} alarms, minor"),
                    _ => (CdsShapeIndicatorKind.Stable, "Nominal"),
                };
                tile.Load.Value = Math.Round(reading.Actual * 100 / rating);
                tile.Load.HelperText = $"{reading.Actual:N0} of {rating:N0} kW";
                if (tile.Trend is not null)
                {
                    var points = new CdsChartPoint[13];
                    for (int i = 0; i < points.Length; i++)
                    {
                        int t = now - (12 - i) * 10;
                        points[i] = new("Output", fleet.Time(t), fleet.Read(s, t, tile.Array).Actual);
                    }
                    tile.Trend.Data = points;
                }
            }
        }

        density.SelectionChanged += (_, _) => Build();
        zones.Toggled += (_, _) => Build();
        refresh = Draw;
        Build();
        return PageBody("Array mosaic", Row(density, zones, cycle), summary, host);
    }
}
