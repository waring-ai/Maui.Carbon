using System.Collections;
using System.ComponentModel;
using System.Diagnostics;

namespace Maui.Carbon.Daylight;

// Screen 6: every inverter (3,072 rows) in one virtualized, sortable, searchable, selectable and expandable table,
// whose bound cells change each simulated minute.
public partial class OperationsPage
{
    InverterRow[] inverters = [];
    readonly List<InverterRow> dispatchSelection = [];

    static readonly ValueMap<AlarmSeverity?, CdsIconIndicatorKind> SeverityKind = new(s => s switch
    {
        AlarmSeverity.Critical => CdsIconIndicatorKind.Failed,
        AlarmSeverity.Major => CdsIconIndicatorKind.CautionMajor,
        AlarmSeverity.Minor => CdsIconIndicatorKind.CautionMinor,
        _ => CdsIconIndicatorKind.Normal,
    });
    static readonly ValueMap<double, double?> Percent = new(v => Math.Round(v * 100));

    View InverterMatrix()
    {
        inverters = fleet.Sites.SelectMany(s => Enumerable.Range(0, 64).Select(n => new InverterRow(s, n / 8, n % 8))).ToArray();
        foreach (var row in inverters) row.Update(fleet);
        var table = new CdsDataTable
        {
            Title = "Inverters",
            Description = "Every inverter in the portfolio, sampled each simulated minute. Expand a row for its two-hour trend.",
            IsSortable = true,
            IsSearchable = true,
            SearchPlaceholder = "Find a site or inverter",
            Selection = CdsDataTableSelection.Multi,
            IsExpandable = true,
            StickyHeader = true,
            UseZebraStyles = true,
            Size = CdsSize.Sm,
            RowKeySelector = r => ((InverterRow)r).Key,
            RowNameSelector = r => ((InverterRow)r).Name,
        };
        void Column(string key, string header, GridLength width, Func<InverterRow, object?> value, CdsTableAlignment align = CdsTableAlignment.Start, DataTemplate? cell = null) =>
            table.Headers.Add(new() { Key = key, Header = header, Width = width, Align = align, ValueSelector = r => value((InverterRow)r), CellTemplate = cell });
        static DataTemplate Number(Action<CdsText> bind) => new(() =>
        {
            var text = Text("");
            text.HorizontalTextAlignment = TextAlignment.End;
            bind(text);
            return text;
        });
        Column("Name", "Inverter", GridLength.Star, r => r.Name);
        Column("Status", "Status", new GridLength(250), r => r.Status, cell: new DataTemplate(() =>
        {
            var indicator = new CdsIconIndicator();
            indicator.SetBinding(CdsIconIndicator.KindProperty, static (InverterRow r) => r.Severity, converter: SeverityKind);
            indicator.SetBinding(CdsIconIndicator.LabelProperty, static (InverterRow r) => r.Status);
            return indicator;
        }));
        Column("Output", "Output kW", new GridLength(110), r => r.Output, CdsTableAlignment.End, Number(t => t.SetBinding(Label.TextProperty, static (InverterRow r) => r.Output, stringFormat: "{0:N1}")));
        Column("Load", "Load", new GridLength(150), r => r.Load, cell: new DataTemplate(() =>
        {
            var bar = new CdsProgressBar { Label = "Load", HideLabel = true, Max = 100, Size = CdsProgressBarSize.Small, VerticalOptions = LayoutOptions.Center };
            bar.SetBinding(CdsProgressBar.ValueProperty, static (InverterRow r) => r.Load, converter: Percent);
            return bar;
        }));
        Column("Temperature", "Cabinet °C", new GridLength(110), r => r.Temperature, CdsTableAlignment.End, Number(t => t.SetBinding(Label.TextProperty, static (InverterRow r) => r.Temperature, stringFormat: "{0:N1}")));
        Column("Efficiency", "Efficiency %", new GridLength(120), r => r.Efficiency, CdsTableAlignment.End, Number(t => t.SetBinding(Label.TextProperty, static (InverterRow r) => r.Efficiency, stringFormat: "{0:N1}")));
        table.ExpandedRowTemplate = new DataTemplate(() =>
        {
            var chart = new CdsSparklineChart { HeightRequest = 72 };
            var details = Text("", CdsTypeStyle.BodyCompact01);
            var view = Stack(details, chart);
            InverterRow? bound = null;
            void Fill()
            {
                if (bound is null) return;
                chart.Data = InverterTrend(bound);
                details.Text = $"{bound.Name} · {bound.Status} · {bound.Temperature:N1} °C · {bound.Updates} live samples";
            }
            void Changed(object? s, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(InverterRow.Output)) Fill(); }
            view.BindingContextChanged += (_, _) =>
            {
                if (bound is not null) bound.PropertyChanged -= Changed;
                bound = view.BindingContext as InverterRow;
                if (bound is not null) bound.PropertyChanged += Changed;
                Fill();
            };
            return view;
        });
        var summary = Text("");
        var live = Toggle("Update every row", on: true);
        var filter = Switcher("Inverters to show", "All inverters", "With alarms", "Cabinet above 45 °C");
        InverterRow[] shown = [];
        void Show(bool force)
        {
            InverterRow[] next = filter.SelectedIndex switch
            {
                1 => inverters.Where(r => r.Severity.HasValue).ToArray(),
                2 => inverters.Where(r => r.Temperature > 45).ToArray(),
                _ => inverters,
            };
            if (!force && next.SequenceEqual(shown)) return;
            shown = next;
            table.ItemsSource = shown;
        }
        filter.SelectionChanged += (_, _) => Show(true);
        IList Chosen() => table.SelectedRows;
        table.BatchActions.Add(new()
        {
            Label = "Acknowledge alarms",
            Icon = CdsIconName.Checkmark,
            Command = new Command(() =>
            {
                int count = 0;
                foreach (InverterRow row in Chosen())
                    if (fleet.AlarmAt(row.Site, row.Array, row.Inverter, fleet.Minute) is { } alarm) { fleet.Acknowledge(alarm); count++; }
                table.ClearSelection();
                CdsToast.Show(this, new CdsToastOptions { Kind = CdsNotificationKind.Success, Title = $"Acknowledged {count} alarms", Timeout = 4000 });
            }),
        });
        table.BatchActions.Add(new()
        {
            Label = "Plan dispatch",
            Icon = CdsIconName.Calendar,
            Command = new Command(() =>
            {
                dispatchSelection.Clear();
                dispatchSelection.AddRange(Chosen().Cast<InverterRow>());
                table.ClearSelection();
                Go(9);
            }),
        });
        table.RowActions.Add(new() { Label = "Open site workspace", Command = new Command<InverterRow>(r => Open(r.Site)) });
        table.RowActions.Add(new()
        {
            Label = "Plan dispatch",
            Command = new Command<InverterRow>(r => { dispatchSelection.Clear(); dispatchSelection.Add(r); Go(9); }),
        });
        refresh = () =>
        {
            if (!live.IsToggled) return;
            long start = Stopwatch.GetTimestamp();
            foreach (var row in inverters) row.Update(fleet);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Show(false);
            summary.Text = $"{shown.Length:N0} of {inverters.Length:N0} inverters · {inverters.Count(r => r.Severity.HasValue)} alarming · " +
                $"{inverters.Length:N0} rows updated in {ms:N1} ms · {fleet.Time(fleet.Minute):HH:mm} station time";
        };
        Show(true);
        refresh();
        return FillBody("Inverter matrix", table, Row(filter, live), summary);
    }

    CdsChartPoint[] InverterTrend(InverterRow row)
    {
        var points = new CdsChartPoint[25];
        for (int i = 0; i < points.Length; i++)
        {
            int t = fleet.Minute - (24 - i) * 5;
            points[i] = new("Output", fleet.Time(t), fleet.Read(row.Site, t, row.Array, row.Inverter).Actual);
        }
        return points;
    }
}
