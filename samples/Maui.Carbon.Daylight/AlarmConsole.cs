using System.Text;

namespace Maui.Carbon.Daylight;

// Screen 10: an alarm storm. The intensity raises up to ten times the usual alarm rate across 3,072 inverters; alarms
// reach a live table, a 48-item accordion, a scrolling log, actionable notifications, the header panel and toasts.
public partial class OperationsPage
{
    static readonly CdsNotificationKind[] BurstKinds = [CdsNotificationKind.Info, CdsNotificationKind.Success, CdsNotificationKind.Warning, CdsNotificationKind.Error];

    View AlarmConsole()
    {
        var intensity = new CdsSlider { Label = "Storm intensity (times the usual alarm rate)", Min = 0, Max = 10, Step = .5, Value = fleet.StormIntensity };
        intensity.ValueChanged += (_, _) => fleet.StormIntensity = intensity.Value;
        var toastCritical = Toggle("Toast each new critical alarm", on: true);
        var acking = new CdsInlineLoading { IsVisible = false };
        var counts = new[]
        {
            new CdsIconIndicator { Kind = CdsIconIndicatorKind.Failed },
            new CdsIconIndicator { Kind = CdsIconIndicatorKind.CautionMajor },
            new CdsIconIndicator { Kind = CdsIconIndicatorKind.CautionMinor },
            new CdsIconIndicator { Kind = CdsIconIndicatorKind.Succeeded },
        };
        var actionable = new VerticalStackLayout { Spacing = 8 };

        var table = new CdsDataTable
        {
            Title = "Active alarms", IsSortable = true, IsSearchable = true, StickyHeader = true, HeightRequest = 520, Size = CdsSize.Sm,
            RowKeySelector = r => ((Alarm)r).Key, RowNameSelector = r => ((Alarm)r).Message,
        };
        void Column(string header, GridLength width, Func<Alarm, object?> value) =>
            table.Headers.Add(new() { Key = header, Header = header, Width = width, ValueSelector = r => value((Alarm)r) });
        Column("Severity", new GridLength(110), a => a.Severity.ToString());
        Column("Site", GridLength.Star, a => a.Site.Name);
        Column("Equipment", new GridLength(110), a => a.Equipment);
        Column("Message", new GridLength(240), a => a.Message);
        Column("Raised", new GridLength(90), a => fleet.Time(a.Since).ToString("HH:mm"));
        Column("State", new GridLength(130), a => fleet.IsAcknowledged(a) ? "Acknowledged" : "Open");
        table.EmptyState = new CdsDataTableEmptyState { Title = "No active alarms", Description = "Raise the storm intensity to generate alarms." };

        var bySite = new CdsAccordion { Size = CdsSize.Sm };
        var siteBodies = fleet.Sites.Select(_ => Text("")).ToArray();
        foreach (var (s, i) in fleet.Sites.Select((s, i) => (s, i)))
            bySite.Items.Add(new CdsAccordionItem { Title = s.Name, Body = siteBodies[i] });
        var log = new CdsCodeSnippet { Type = CdsCodeSnippetType.Multi, Label = "Alarm log", MaxCollapsedNumberOfRows = 20, MaxExpandedNumberOfRows = 200 };
        var logLines = new LinkedList<string>();
        var tabs = new CdsTabs { Label = "Alarm views" };
        tabs.Items.Add(new CdsTab { Text = "Active alarms", Body = table });
        tabs.Items.Add(new CdsTab { Text = "By site", Body = bySite });
        tabs.Items.Add(new CdsTab { Text = "Log", Body = log });

        var seen = new HashSet<string>(activeAlarms.Select(a => a.Key));
        string drawn = "";
        void Draw(bool force = false)
        {
            var alarms = activeAlarms;
            var fresh = alarms.Where(a => seen.Add(a.Key)).ToArray();
            foreach (var a in fresh)
            {
                logLines.AddFirst($"{fleet.Time(fleet.Minute):HH:mm}  {a.Severity,-8}  {a.Site.Name,-24}  {a.Equipment,-6}  {a.Message}");
                if (logLines.Count > 400) logLines.RemoveLast();
                if (toastCritical.IsToggled && a.Severity == AlarmSeverity.Critical)
                    CdsToast.Show(this, new CdsToastOptions { Kind = CdsNotificationKind.Error, Title = a.Message, Subtitle = $"{a.Site.Name} {a.Equipment}", Caption = fleet.Time(a.Since).ToString("HH:mm") });
            }
            if (fresh.Length > 0) log.Code = string.Join("\n", logLines);
            string signature = string.Join(",", alarms.Select(a => a.Key + fleet.IsAcknowledged(a)));
            if (!force && signature == drawn) return;
            drawn = signature;
            table.ItemsSource = alarms.ToArray();
            for (int i = 0; i < 3; i++)
                counts[i].Label = $"{(AlarmSeverity)i}: {alarms.Count(a => a.Severity == (AlarmSeverity)i)}";
            counts[3].Label = $"Acknowledged: {alarms.Count(fleet.IsAcknowledged)}";
            foreach (var (s, i) in fleet.Sites.Select((s, i) => (s, i)))
            {
                var mine = alarms.Where(a => a.Site == s).ToArray();
                bySite.Items[i].Title = mine.Length == 0 ? $"{s.Name} · no alarms" : $"{s.Name} · {mine.Length} alarms";
                siteBodies[i].Text = mine.Length == 0 ? "All 64 inverters nominal." : string.Join("\n", mine.Select(a => $"{a.Equipment}  {a.Severity}  {a.Message}" + (fleet.IsAcknowledged(a) ? "  (acknowledged)" : "")));
            }
            foreach (var old in actionable.Children.OfType<View>().ToArray()) { actionable.Remove(old); old.DisconnectHandlers(); }
            foreach (var a in alarms.Where(a => a.Severity == AlarmSeverity.Critical && !fleet.IsAcknowledged(a)).Take(4))
            {
                var note = new CdsActionableNotification(CdsNotificationKind.Error, a.Message, $"{a.Site.Name} {a.Equipment}, raised {fleet.Time(a.Since):HH:mm}", "Acknowledge") { IsInline = true, IsLowContrast = true };
                note.ActionClicked += (_, _) => { fleet.Acknowledge(a); Draw(force: true); };
                actionable.Add(note);
            }
        }

        table.RowActions.Add(new() { Label = "Acknowledge", Command = new Command<Alarm>(a => { fleet.Acknowledge(a); Draw(force: true); }) });
        table.RowActions.Add(new() { Label = "Open site workspace", Command = new Command<Alarm>(a => Open(a.Site)) });
        var burst = Button("Show 25 toasts", () =>
        {
            for (int i = 0; i < 25; i++)
                CdsToast.Show(this, new CdsToastOptions { Kind = BurstKinds[i % BurstKinds.Length], Title = $"Burst notification {i + 1} of 25", Subtitle = "Overlay stacking test", Timeout = 6000 });
        });
        var ackAll = new CdsButton { Text = "Acknowledge all alarms", Kind = CdsButtonKind.Secondary };
        ackAll.Command = new Command(async () =>
        {
            ackAll.IsEnabled = false;
            acking.IsVisible = true;
            acking.Status = CdsInlineLoadingStatus.Active;
            acking.Description = $"Acknowledging {activeAlarms.Count} alarms";
            await Task.Delay(800);
            foreach (var a in activeAlarms) fleet.Acknowledge(a);
            acking.Status = CdsInlineLoadingStatus.Finished;
            acking.Description = "All alarms acknowledged";
            Draw(force: true);
            await Task.Delay(1500);
            acking.IsVisible = false;
            ackAll.IsEnabled = true;
        });
        refresh = () => Draw();
        Draw(force: true);
        return PageBody("Alarm console", Pair(intensity, Stack(toastCritical, Row(burst, ackAll, acking))),
            Row(counts), actionable, tabs);
    }
}
