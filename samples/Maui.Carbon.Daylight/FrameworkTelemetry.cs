using System.Diagnostics;

namespace Maui.Carbon.Daylight;

// Screen 11: the Maui.Carbon meter read live (draws, visuals, measures, arranges, rebuilds, activations, theme switches,
// loop ticks per component), with process memory and GC counts, so the other screens' cost can be watched as they run.
public partial class OperationsPage
{
    static string Short(string instrument) => instrument.Replace("carbon.", "").Replace(".duration", "");

    View FrameworkTelemetry()
    {
        var headline = Text("", CdsTypeStyle.Heading03);
        var process = Text("");
        var themes = Text("");
        var perSecond = new CdsLineChart
        {
            Title = "Framework time per second, last 2 minutes (ms)", HeightRequest = 340,
            BottomAxis = TimeAxis(), LeftAxis = ValueAxis("ms"),
        };
        var byComponent = new CdsStackedBarChart
        {
            Title = "Time by component, last 10 seconds (ms)", HeightRequest = 380,
            LeftAxis = LabelsAxis(), BottomAxis = ValueAxis("ms"),
        };
        var table = new CdsDataTable
        {
            Title = "Instruments by component", Description = "Totals since launch; p95 over each series' latest 512 measurements.",
            IsSortable = true, IsSearchable = true, Size = CdsSize.Sm, StickyHeader = true, HeightRequest = 480,
            RowKeySelector = r => ((MeterSeries)r).Instrument + "/" + ((MeterSeries)r).Component,
        };
        void Column(string header, GridLength width, Func<MeterSeries, object?> value, CdsTableAlignment align = CdsTableAlignment.End) =>
            table.Headers.Add(new() { Key = header, Header = header, Width = width, Align = align, ValueSelector = r => value((MeterSeries)r) });
        Column("Instrument", new GridLength(140), s => Short(s.Instrument), CdsTableAlignment.Start);
        Column("Component", GridLength.Star, s => s.Component, CdsTableAlignment.Start);
        Column("Count", new GridLength(100), s => s.Count);
        Column("Last second", new GridLength(110), s => s.WindowCount);
        Column("Mean ms", new GridLength(100), s => Math.Round(s.MeanMs, 3));
        Column("p95 ms", new GridLength(100), s => Math.Round(s.P95Ms, 3));
        Column("Max ms", new GridLength(100), s => Math.Round(s.MaxMs, 2));
        var gc = Button("Collect garbage now", () => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); });
        var cycle = Button("Cycle app theme", CycleTheme);

        void Draw()
        {
            if (meterHistory.Count == 0) return;
            var last = meterHistory[^1].Series;
            double Ms(MeterSeries[] window, string instrument) => window.Where(s => Short(s.Instrument) == instrument).Sum(s => s.WindowMs);
            long Count(MeterSeries[] window, string instrument) => window.Where(s => Short(s.Instrument) == instrument).Sum(s => s.WindowCount);
            headline.Text = $"Last second: {Count(last, "draw"):N0} draws ({Ms(last, "draw"):N1} ms) · {Count(last, "measure"):N0} measures · " +
                $"{Count(last, "arrange"):N0} arranges · {Count(last, "rebuild"):N0} rebuilds";
            using var self = Process.GetCurrentProcess();
            process.Text = $"Managed heap {GC.GetTotalMemory(false) / 1048576d:N1} MB · working set {self.WorkingSet64 / 1048576d:N0} MB · " +
                $"GC {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} (gen 0/1/2) · " +
                $"{pages.Count} screens built · simulation tick {(tickCount == 0 ? 0 : updateTicks * 1000d / Stopwatch.Frequency / tickCount):N2} ms mean";
            themes.Text = themeSwitches.Count == 0 ? "No theme switches yet. Use Cycle app theme or the header action."
                : $"{themeSwitches.Count} theme switches · last {themeSwitches[^1].Ms:N0} ms · mean {themeSwitches.Average(t => t.Ms):N0} ms · slowest {themeSwitches.Max(t => t.Ms):N0} ms";
            var points = new List<CdsChartPoint>();
            string[] shown = ["draw", "visuals", "measure", "arrange", "rebuild", "activation"];
            for (int i = 0; i < meterHistory.Count; i++)
            {
                var (at, window) = meterHistory[i];
                foreach (var name in shown) points.Add(new(name, at, Math.Round(Ms(window, name), 2)));
            }
            perSecond.Data = points;
            var recent = meterHistory.TakeLast(10).SelectMany(w => w.Series).GroupBy(s => (Instrument: Short(s.Instrument), s.Component))
                .Select(g => (g.Key.Instrument, g.Key.Component, Ms: g.Sum(s => s.WindowMs))).ToArray();
            var top = recent.GroupBy(r => r.Component).OrderByDescending(g => g.Sum(r => r.Ms)).Take(12).Select(g => g.Key).ToHashSet();
            byComponent.Data = recent.Where(r => top.Contains(r.Component) && shown.Contains(r.Instrument))
                .Select(r => new CdsChartPoint(r.Instrument, r.Component, Math.Round(r.Ms, 2))).ToArray();
            table.ItemsSource = last.OrderByDescending(s => s.TotalMs).ToArray();
        }
        refresh = Draw;
        Draw();
        return PageBody("Framework telemetry", headline, process, themes, Row(cycle, gc), Pair(perSecond, byComponent), table);
    }
}
