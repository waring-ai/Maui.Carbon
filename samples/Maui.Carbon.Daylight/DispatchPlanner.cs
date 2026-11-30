namespace Maui.Carbon.Daylight;

// Screen 9: a long, stateful form. Every Carbon input kind, a crew roster that grows by the hundred, live progress
// steps, validation on submit with a summary, a confirmation modal, and dispatched orders in an accordion.
public partial class OperationsPage
{
    static readonly string[] CrewRoles = ["Electrician", "Technician", "Safety lead", "Drone pilot"];
    static readonly string[] CrewNames = ["Ana Sousa", "Marco Bianchi", "Kaia Ngata", "Diego Reyes", "Lena Fischer", "Tomás Silva", "Ruth Okafor", "Iris Novak"];
    int dispatchedOrders;

    View DispatchPlanner()
    {
        var steps = new CdsProgressIndicator { SpaceEqually = true };
        foreach (var label in new[] { "Scope", "Crew", "Schedule", "Review" }) steps.Steps.Add(new CdsProgressStep { Label = label });
        var summaryError = new CdsInlineNotification { Kind = CdsNotificationKind.Error, Title = "Fix the highlighted fields", IsVisible = false };

        var siteBox = new CdsComboBox { Label = "Site", Placeholder = "Choose a site", ItemsSource = fleet.Sites.Select(s => s.Name).ToArray() };
        var inverterPick = new CdsMultiSelect { Label = "Inverters", Placeholder = "Choose inverters", IsFilterable = true, SelectAllLabel = "All inverters", ItemsSource = Array.Empty<string>() };
        var chosenTags = new CdsTagSet { MaxVisible = 8, ShowAllTagsLabel = "View all", AllTagsModalTitle = "Inverters in this order" };
        var work = new CdsRadioButtonGroup { Legend = "Work type" };
        foreach (var kind in new[] { "Inspection", "Repair", "Replacement", "Panel cleaning" }) work.Items.Add(new CdsRadioButton(kind, kind));
        work.Items[0].IsChecked = true;
        var priority = new CdsDropdown { Label = "Priority", ItemsSource = new[] { "P1, within 4 hours", "P2, same day", "P3, this week", "P4, next maintenance window" } };
        priority.SelectedItem = "P2, same day";

        var date = new CdsDatePicker { Label = "Start date", Type = CdsDatePickerType.Single, MinDate = fleet.Time(fleet.Minute).Date };
        var time = new CdsTimePicker { Label = "Start time", Placeholder = "hh:mm", Is24Hour = true };
        var window = new CdsSlider { Label = "Working window (hour of day)", IsRange = true, Min = 4, Max = 22, Step = 1, Value = 7, UpperValue = 17 };
        var crewSize = new CdsNumberInput { Label = "Crew size", Value = 4, Min = 1, Max = 400, Step = 1 };
        var isolate = Toggle("Isolate the affected arrays during work");
        var checks = new CdsCheckboxGroup { Legend = "Safety checks" };
        foreach (var check in new[] { "Lockout and tagout planned", "Arc flash PPE issued", "Permit to work signed", "Weather window confirmed" })
            checks.Items.Add(new CdsCheckbox(check));
        var roster = new VerticalStackLayout { Spacing = 8 };
        var rosterCount = Text("No crew assigned yet.");
        int crewSerial = 0;
        void AddCrew(int count)
        {
            for (int n = 0; n < count; n++)
            {
                int serial = crewSerial++;
                var row = new Grid { ColumnSpacing = 16, ColumnDefinitions = [new(GridLength.Star), new(new GridLength(180)), new(new GridLength(140)), new(GridLength.Auto), new(GridLength.Auto)] };
                var name = new CdsTextInput { Label = "Name", Text = CrewNames[serial % CrewNames.Length] + (serial >= CrewNames.Length ? $" {serial / CrewNames.Length + 1}" : "") };
                var role = new CdsSelect { Label = "Role", ItemsSource = CrewRoles, SelectedIndex = serial % CrewRoles.Length };
                var shift = new CdsNumberInput { Label = "Hours", Value = 8, Min = 1, Max = 14, Step = 1 };
                var certified = new CdsToggle { LabelText = "Certified", IsToggled = serial % 3 != 2 };
                var remove = new CdsIconButton(CdsIconName.TrashCan, $"Remove {name.Text}", CdsIconButtonKind.Ghost) { VerticalOptions = LayoutOptions.End };
                remove.Command = new Command(() => { roster.Remove(row); row.DisconnectHandlers(); ShowRoster(); });
                row.Add(name); row.Add(role, 1); row.Add(shift, 2); row.Add(certified, 3); row.Add(remove, 4);
                roster.Add(row);
            }
            ShowRoster();
        }
        void ShowRoster()
        {
            rosterCount.Text = roster.Count == 0 ? "No crew assigned yet." : $"{roster.Count} crew members assigned.";
            Progress();
        }
        var clearRoster = new CdsButton
        {
            Text = "Clear roster", Kind = CdsButtonKind.Ghost,
            Command = new Command(() =>
            {
                var rows = roster.Children.OfType<View>().ToArray();
                roster.Clear();
                foreach (var row in rows) row.DisconnectHandlers();
                ShowRoster();
            }),
        };

        var notes = new CdsTextArea { Label = "Notes for the crew", EnableCounter = true, MaxCount = 600 };
        var help = new CdsToggletip
        {
            Label = "About isolation",
            Text = "Isolating an array takes its eight inverters offline for the whole working window. Every safety check must be complete first.",
        };
        var orders = new CdsAccordion();
        var noOrders = Text("No crews dispatched this shift.");

        void Progress()
        {
            steps.Steps[0].IsComplete = siteBox.SelectedItem is not null && inverterPick.SelectedCount > 0;
            steps.Steps[1].IsComplete = roster.Count > 0;
            steps.Steps[2].IsComplete = date.Value is not null && time.Time is not null;
            steps.CurrentIndex = steps.Steps.TakeWhile(s => s.IsComplete).Count() is var done && done > 3 ? 3 : done;
        }

        void Scope(Station? s, IEnumerable<string>? chosen = null)
        {
            inverterPick.ItemsSource = s is null ? Array.Empty<string>()
                : Enumerable.Range(0, 64).Select(n => $"A{n / 8 + 1}.{n % 8 + 1}").ToArray();
            if (chosen is not null) inverterPick.SelectedItems = chosen.ToList<object>();
            Tags();
        }
        void Tags()
        {
            chosenTags.Items.Clear();
            foreach (var item in inverterPick.SelectedItems?.Cast<string>() ?? [])
                chosenTags.Items.Add(new CdsTagSetItem { Text = item, Type = CdsTagType.Blue });
            Progress();
        }
        siteBox.SelectionChanged += (_, _) => Scope(fleet.Sites.FirstOrDefault(s => s.Name == (string?)siteBox.SelectedItem));
        inverterPick.SelectionChanged += (_, _) => Tags();
        date.DateChanged += (_, _) => Progress();
        time.TextChanged += (_, _) => Progress();

        bool Validate()
        {
            var problems = new List<string>();
            siteBox.IsInvalid = siteBox.SelectedItem is null;
            siteBox.InvalidText = "Choose the site the crew goes to.";
            if (siteBox.IsInvalid) problems.Add("site");
            inverterPick.IsInvalid = inverterPick.SelectedCount == 0;
            inverterPick.InvalidText = "Choose at least one inverter.";
            if (inverterPick.IsInvalid) problems.Add("inverters");
            date.IsInvalid = date.Value is null;
            date.InvalidText = "Choose a start date.";
            if (date.IsInvalid) problems.Add("start date");
            time.IsInvalid = time.Time is null;
            time.InvalidText = "Enter a start time as hh:mm.";
            if (time.IsInvalid) problems.Add("start time");
            crewSize.IsInvalid = roster.Count > 0 && crewSize.Value < roster.Count;
            crewSize.InvalidText = $"Crew size must cover the {roster.Count} people on the roster.";
            if (crewSize.IsInvalid) problems.Add("crew size");
            bool safe = !isolate.IsToggled || checks.Items.All(c => c.IsChecked);
            checks.IsInvalid = !safe;
            checks.InvalidText = "Complete every safety check before isolating arrays.";
            if (!safe) problems.Add("safety checks");
            if (roster.Count == 0) problems.Add("crew roster");
            summaryError.Subtitle = problems.Count == 0 ? "" : "Check the " + string.Join(", ", problems) + ".";
            summaryError.IsVisible = problems.Count > 0;
            return problems.Count == 0;
        }

        string Describe() =>
            $"{work.SelectedValue} at {siteBox.SelectedItem} on {inverterPick.SelectedCount} inverters, {roster.Count} crew, " +
            $"{date.Value:dd MMM} from {time.Text}, window {window.Value:0}:00 to {window.UpperValue:0}:00, {priority.SelectedItem}" +
            (isolate.IsToggled ? ". The affected arrays will be isolated." : ".");

        var review = new CdsButton
        {
            Text = "Review dispatch",
            Command = new Command(() =>
            {
                if (!Validate()) return;
                steps.CurrentIndex = 3;
                DispatchSummary.Text = Describe();
                DispatchConfirm.IsDanger = isolate.IsToggled;
                DispatchConfirm.PrimaryButtonText = isolate.IsToggled ? "Isolate and dispatch" : "Dispatch crew";
                DispatchConfirm.IsOpen = true;
            }),
        };
        DispatchConfirm.RequestClose += (_, _) => DispatchConfirm.IsOpen = false;
        DispatchConfirm.RequestSubmit += (_, _) =>
        {
            if (!DispatchConfirm.IsOpen) return;
            DispatchConfirm.IsOpen = false;
            dispatchedOrders++;
            noOrders.IsVisible = false;
            orders.Items.Insert(0, new CdsAccordionItem { Title = $"Work order {dispatchedOrders:000} · {siteBox.SelectedItem}", Body = Text(Describe()) });
            CdsToast.Show(this, new CdsToastOptions { Kind = CdsNotificationKind.Success, Title = $"Crew dispatched to {siteBox.SelectedItem}", Subtitle = $"Work order {dispatchedOrders:000}", Timeout = 5000 });
        };

        refresh = () =>
        {
            if (dispatchSelection.Count == 0) return;
            var first = dispatchSelection[0].Site;
            siteBox.SelectedItem = first.Name;
            Scope(first, dispatchSelection.Where(r => r.Site == first).Select(r => r.Equipment));
            dispatchSelection.Clear();
        };
        crewPlanner = (AddCrew, Validate, () => roster.Count, () =>
        {
            siteBox.SelectedItem = fleet.Sites[0].Name;
            Scope(fleet.Sites[0], ["A1.1", "A1.2"]);
            date.Value = fleet.Time(fleet.Minute).Date.AddDays(1);
            time.Text = "07:30";
            crewSize.Value = Math.Max(4, roster.Count);
            Progress();
        }, () => review.Command!.Execute(null));

        Progress();
        var form = new CdsForm { Spacing = 24 };
        foreach (var part in new View[] {
            summaryError,
            new CdsFormGroup { Legend = "Scope", Body = Stack(siteBox, inverterPick, chosenTags, Pair(work, priority)) },
            new CdsFormGroup { Legend = "Crew roster", Body = Stack(rosterCount,
                Row(Button("Add 10 crew", () => AddCrew(10)), Button("Add 100 crew", () => AddCrew(100)), clearRoster), roster) },
            new CdsFormGroup { Legend = "Schedule", Body = Stack(Pair(date, time), window, crewSize, Row(isolate, help), checks) },
            notes,
            review }) form.Add(part);
        return PageBody("Dispatch planner", steps, Pair(form, Card("Dispatched this shift", Stack(noOrders, orders)), 2.2));
    }

    (Action<int> AddCrew, Func<bool> Validate, Func<int> RosterCount, Action FillValid, Action Review)? crewPlanner;
}
