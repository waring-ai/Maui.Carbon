namespace Maui.Carbon.Daylight;

public partial class OperationsPage
{
    Handover? preview;
    VerticalStackLayout? reportList;
    CdsText? article;
    int reportMinute;

    void ConfigureReports()
    {
        Period.ItemsSource = new[] { "1 hour", "6 hours", "24 hours" };
        PreviewStep.Shown += (_, _) =>
        {
            Station[] sites = Scope.SelectedItem switch { "Analysis comparison" => Selected(), "All sites" => fleet.Sites, _ => [site] };
            int span = Period.SelectedIndex switch { 0 => 1, 2 => 24, _ => 6 };
            preview = fleet.Snapshot(sites, reportMinute, span, ReportNote.Text ?? "");
            Preview.Text = preview.Body;
        };
        Composer.Submitted += (_, _) =>
        {
            if (preview is null) return;
            fleet.Reports.Insert(0, preview);
            Composer.IsOpen = false;
            Go(5);
            ListReports();
            article!.Text = preview.Body;
        };
    }
    void BeginReport()
    {
        reportMinute = route == 3 ? frozen ?? fleet.Minute : fleet.Minute;
        preview = null;
        Scope.ItemsSource = comparison.Count > 0 ? new[] { "Analysis comparison", site.Name, "All sites" } : new[] { site.Name, "All sites" };
        Scope.SelectedIndex = 0;
        Period.SelectedIndex = hours == 24 ? 2 : hours == 1 ? 0 : 1;
        ReportNote.Text = "";
        Composer.IsOpen = true;
    }
    void ListReports()
    {
        if (reportList is null) return;
        reportList.Clear();
        foreach (var doc in fleet.Reports)
            reportList.Add(Button(doc.Title, () => article!.Text = doc.Body));
        if (fleet.Reports.Count == 0) reportList.Add(Text("No published reports this shift."));
    }
    View Reports()
    {
        reportList = Stack();
        article = Text(fleet.Reports.FirstOrDefault()?.Body ?? "Published readings appear here.");
        ListReports();
        return PageBody("Shift reports", Button("Create handover", BeginReport),
            Pair(Card("Published handovers", reportList), Card("Shift record", article), .65));
    }
}
