using System.ComponentModel;
using Maui.Carbon.Relay.ViewModels;

namespace Maui.Carbon.Relay.Views;

/// <summary>
/// The create-issue wizard. Bindings carry the values; this code-behind adapts the progress indicator's step clicks, the
/// labels multi-select, field blur (validation shows after a field is left), the progress steps' invalid marks and the
/// review list rows (structured list rows take views, not a template). Steps 2 to 4 are lazy views, built the first time
/// they show, so their controls are found and wired when each one is built.
/// </summary>
public partial class CreateIssueView : ContentView
{
    CreateIssueViewModel? _vm;
    CdsTimePicker? _reminderPicker;
    CdsStructuredList? _reviewList;

    public CreateIssueView()
    {
        InitializeComponent();
        CdsTokens.SetColor(Scroller, VisualElement.BackgroundColorProperty, CdsColorKeys.Background);
    }

    void OnDetailsBuilt(object? sender, EventArgs e)
    {
        var step = (CdsLazyView)sender!;
        step.Content!.FindByName<CdsTextInput>("SummaryInput").FocusLost += (_, _) => _vm?.TouchField("title");
        step.Content.FindByName<CdsTextArea>("DescriptionInput").FocusLost += (_, _) => _vm?.TouchField("description");
        step.Content.FindByName<CdsMultiSelect>("LabelsSelect").SelectionChanged += OnLabelsChanged;
    }

    void OnScheduleBuilt(object? sender, EventArgs e)
    {
        _reminderPicker = ((CdsLazyView)sender!).Content!.FindByName<CdsTimePicker>("ReminderPicker");
        SyncTimeZones();
    }

    void OnReviewBuilt(object? sender, EventArgs e)
    {
        _reviewList = ((CdsLazyView)sender!).Content!.FindByName<CdsStructuredList>("ReviewList");
        BuildReview();
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = BindingContext as CreateIssueViewModel;
        if (_vm is null) return;
        _vm.PropertyChanged += OnViewModelChanged;
        SyncTimeZones();
        SyncInvalidSteps();
        BuildReview();
    }

    void SyncTimeZones()
    {
        if (_vm is null || _reminderPicker is null) return;
        _reminderPicker.TimeZones.Clear();
        foreach (var zone in _vm.TimeZones) _reminderPicker.TimeZones.Add(zone);
        _reminderPicker.SelectedTimeZone = _vm.ReminderTimeZone;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CreateIssueViewModel.InvalidSteps):
                SyncInvalidSteps();
                break;
            case nameof(CreateIssueViewModel.ReviewRows):
                BuildReview();
                break;
            case nameof(CreateIssueViewModel.StepIndex):
                _ = Scroller.ScrollToAsync(0, 0, false);
                break;
        }
    }

    void SyncInvalidSteps()
    {
        if (_vm is null) return;
        for (var i = 0; i < Progress.Steps.Count && i < _vm.InvalidSteps.Count; i++)
        {
            var step = Progress.Steps[i];
            step.IsInvalid = _vm.InvalidSteps[i] && i != _vm.StepIndex;
        }
    }

    /// <summary>Only completed steps can be clicked; the view model decides and moves the indicator itself.</summary>
    void OnStepRequested(object? sender, CdsProgressStepRequestedEventArgs e)
    {
        e.Cancel = true;
        _vm?.GoToStep(e.Index);
    }

    void OnLabelsChanged(object? sender, CdsListBoxSelectionChangedEventArgs e) =>
        _vm?.SetLabels(e.SelectedItems.OfType<string>());

    void BuildReview()
    {
        if (_reviewList is null) return;
        _reviewList.Rows.Clear();
        if (_vm is null) return;
        foreach (var row in _vm.ReviewRows)
        {
            var edit = new CdsLink { Text = "Edit", VerticalOptions = LayoutOptions.Start };
            SemanticProperties.SetDescription(edit, $"Edit {row.Section.ToLowerInvariant()}");
            edit.Clicked += (_, _) => _vm?.EditSectionCommand.Execute(row);
            var item = new CdsStructuredListRow { Label = row.Section };
            item.Cells.Add(row.Section);
            item.Cells.Add(row.Details);
            item.Cells.Add(edit);
            _reviewList.Rows.Add(item);
        }
    }
}
