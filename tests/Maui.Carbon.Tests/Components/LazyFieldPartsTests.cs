namespace Maui.Carbon.Tests.Components;

/// <summary>Field parts that most instances never show stay out of the tree until they do.</summary>
public class LazyFieldPartsTests
{
    static CdsFieldChrome ChromeOf(object field) => Private.Field<CdsFieldChrome>(field, "Chrome");

    [Fact]
    public void A_field_without_a_label_leaves_the_label_row_out_until_it_has_one()
    {
        var input = new CdsTextInput();
        var chrome = ChromeOf(input);
        var row = Private.Field<Grid>(chrome, "_labelRow");
        Assert.Null(row.Parent);

        input.Label = "Cluster name";
        Assert.Same(chrome, row.Parent);
        Assert.Same(row, chrome.Children[0]);

        input.Label = null;
        Assert.Null(row.Parent);
    }

    [Fact]
    public void A_fluid_field_puts_its_label_row_in_the_field()
    {
        var chrome = ChromeOf(new CdsTextInput { Label = "Cluster name" });
        chrome.IsFluid = true;
        var row = Private.Field<Grid>(chrome, "_labelRow");
        Assert.Same(Private.Field<Grid>(chrome, "_field"), row.Parent);
    }

    [Fact]
    public void A_combo_box_builds_its_clear_button_with_the_first_text_just_before_the_chevron()
    {
        var combo = new CdsComboBox { Label = "Region" };
        var clear = Private.Field<CdsPart<CdsListBoxIconButton>>(combo, "_clear");
        Assert.Null(clear.View);

        combo.InputText = "Fra";
        var trailing = ChromeOf(combo).Trailing.Children;
        Assert.NotNull(clear.View);
        Assert.Equal(trailing.IndexOf(Private.Field<Grid>(combo, "ChevronHost")) - 1, trailing.IndexOf(clear.View));
    }

    [Fact]
    public void A_search_builds_its_clear_button_with_the_first_text_and_its_magnifiers_when_they_show()
    {
        var search = new CdsSearch { Label = "Search clusters" };
        var clear = Private.Field<CdsPart<CdsFieldIconButton>>(search, "_clear");
        Assert.Null(clear.View);
        Assert.Null(Private.Field<CdsPart<CdsIcon>>(search, "_fluidMagnifier").View);
        Assert.Null(Private.Field<CdsPart<CdsFieldIconButton>>(search, "_collapsed").View);

        search.Text = "eu";
        Assert.True(clear.View!.IsVisible);
        Assert.Equal("Clear search input", clear.View.Description);
    }

    [Fact]
    public void A_multi_select_adds_its_filter_entry_the_first_time_it_is_filterable()
    {
        var select = new CdsMultiSelect { Label = "Notify me about" };
        var entry = Private.Field<CdsNativeEntry>(select, "Entry");
        Assert.Null(entry.Parent);

        select.IsFilterable = true;
        Assert.NotNull(entry.Parent);
        Assert.True(entry.IsVisible);
    }

    [Fact]
    public void A_tag_builds_its_icon_the_first_time_it_shows_one_in_the_first_column()
    {
        var tag = new CdsTag("Summarized");
        Assert.DoesNotContain(Private.Field<HorizontalStackLayout>(tag, "Row").Children, c => c is CdsIcon);
        tag.Icon = CdsIconName.Add;
        Assert.IsType<CdsIcon>(Private.Field<HorizontalStackLayout>(tag, "Row").Children[0]);

        var dismissible = new CdsDismissibleTag("Region") { Icon = CdsIconName.Add };
        var grid = (Grid)Private.Field<Border>(dismissible, "Pill").Content!;
        Assert.Equal(0, Grid.GetColumn(grid.Children.OfType<CdsIcon>().Single(i => i.Icon == CdsIconName.Add)));
    }

    [Fact]
    public void Range_only_and_optional_parts_join_their_layout_the_first_time_they_show()
    {
        var date = new CdsDatePicker();
        var end = Private.Field<CdsFieldChrome>(date, "EndChrome");
        Assert.Null(end.Parent);
        date.Type = CdsDatePickerType.Range;
        Assert.NotNull(end.Parent);

        var time = new CdsTimePicker();
        var zone = Private.Field<CdsSelect>(time, "ZoneSelect");
        var period = Private.Field<CdsSelect>(time, "PeriodSelect");
        Assert.Null(zone.Parent);
        time.TimeZones.Add("UTC");
        Assert.Same(period.Parent, zone.Parent);
        Assert.Equal(((Layout)period.Parent!).IndexOf(period) + 1, ((Layout)zone.Parent!).IndexOf(zone));

        var slider = new CdsSlider { HideTextInput = true };
        Assert.Null(Private.Field<CdsFieldChrome>(slider, "_lowerBox").Parent);
        slider.HideTextInput = false;
        Assert.NotNull(Private.Field<CdsFieldChrome>(slider, "_lowerBox").Parent);
        Assert.Null(Private.Field<CdsFieldChrome>(slider, "_upperBox").Parent);
    }

    [Fact]
    public void A_hidden_part_can_be_released_and_built_again()
    {
        var host = new Grid();
        var part = new CdsPart<BoxView>(static () => new BoxView(), view => host.Add(view));
        part.IsVisible = true;
        var first = part.View!;

        part.ReleaseHidden();
        Assert.Same(first, part.View);

        part.IsVisible = false;
        part.ReleaseHidden();
        Assert.Null(part.View);
        Assert.Empty(host.Children);

        part.IsVisible = true;
        Assert.NotSame(first, part.View);
        Assert.Single(host.Children);
    }
}
