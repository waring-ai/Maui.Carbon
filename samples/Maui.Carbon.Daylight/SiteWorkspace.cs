namespace Maui.Carbon.Daylight;

public partial class OperationsPage
{
    View Workspace()
    {
        var station = site;
        var tree = new CdsTreeView { Label = "Equipment" };
        var root = new CdsTreeNode { Label = station.Name, IsExpanded = true };
        tree.Nodes.Add(root);
        for (int a = 0; a < 8; a++)
        {
            var branch = new CdsTreeNode { Label = $"Array {a + 1}", Value = (a, -1), IsExpanded = a == 0 };
            root.Children.Add(branch);
            for (int i = 0; i < 8; i++)
                branch.Children.Add(new() { Label = $"Inverter A{a + 1}.{i + 1}", Value = (a, i) });
        }
        var trend = Trend("Output and forecast");
        var heat = new CdsHeatmapChart { Title = "Generation by array and hour (kW)", HeightRequest = 275 };
        var reading = Text("", CdsTypeStyle.Heading03);
        var condition = Text("");
        var live = Text("");
        var icon = new CdsStatusIcon();
        var ack = Button("Acknowledge inverter event", () => { fleet.Acknowledge(station); refresh(); });
        var note = new CdsEditInPlace { Label = "Handover note", Placeholder = "Add your observation", Value = fleet.Notes.GetValueOrDefault(station.Id), EditAlwaysVisible = true };
        note.ValueChanged += (_, e) => fleet.Notes[station.Id] = e.NewTextValue ?? "";
        var detail = Stack(icon, live, condition, ack, note);
        void Inspect()
        {
            Inspector.Body = detail;
            Inspector.Label = station.Name;
            Inspector.IsOpen = true;
        }
        void Draw()
        {
            var selection = tree.SelectedNode?.Value is ValueTuple<int, int> id ? id : (-1, -1);
            int? a = selection.Item1 < 0 ? null : selection.Item1;
            int? i = selection.Item2 < 0 ? null : selection.Item2;
            var point = fleet.Read(station, fleet.Minute, a, i);
            reading.Text = $"{tree.SelectedNode?.Label ?? station.Name} · {point.Actual:N0} kW";
            live.Text = reading.Text;
            icon.Kind = fleet.Fault(station, fleet.Minute) ? CdsStatusIconKind.MinorWarning : CdsStatusIconKind.Normal;
            icon.IconDescription = fleet.Fault(station, fleet.Minute) ? "Derating active" : "Nominal";
            trend.Data = History([station], fleet.Minute, 6, true, a, i);
            heat.Data = Enumerable.Range(0, 8).SelectMany(array => Enumerable.Range(0, 12).Select(h =>
            {
                int t = fleet.Minute - (11 - h) * 60;
                return new CdsChartPoint($"A{array + 1}", fleet.Time(t).ToString("HH:mm"), fleet.Read(station, t, array).Actual);
            })).ToArray();
            condition.Text = $"Site limit {station.Capacity:N0} kW\n" + (station.Id % 12 == 0 ? string.Join("\n", fleet.RecentEvents(station, fleet.Minute)) : "All inverters nominal");
            ack.IsEnabled = fleet.Fault(station, fleet.Minute) && !fleet.Reviewed(station);
        }
        refresh = Draw;
        tree.SelectionChanged += (_, _) => Draw();
        return PageBody(station.Name, Button("Back to site directory", () => Go(1)), Pair(Card("Equipment hierarchy", tree),
            Stack(reading, trend, Button("Inspect equipment", Inspect)), .55), heat,
            Button("Compare with a peer", () => { comparison.Clear(); comparison.Add(station.Id); comparison.Add((station.Id + 1) % 48); Go(3); }));
    }
}
