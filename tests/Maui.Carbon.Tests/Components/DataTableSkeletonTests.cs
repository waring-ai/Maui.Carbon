namespace Maui.Carbon.Tests.Components;

public class DataTableSkeletonTests
{
    [Fact]
    public void Bars_title_and_toolbar_measurements_follow_the_readme()
    {
        Assert.Equal(64, CdsDataTableSkeletonTokens.BarWidth);
        Assert.Equal(16, CdsDataTableSkeletonTokens.BarHeight);
        Assert.Equal((120d, 24d), CdsDataTableSkeletonTokens.TitleBar);
        Assert.Equal((160d, 16d), CdsDataTableSkeletonTokens.DescriptionBar);
        Assert.Equal(150, CdsDataTableSkeletonTokens.ToolbarButtonWidth);
        Assert.Equal(48, CdsDataTableSkeletonTokens.RowHeight);
    }

    [Fact]
    public void Header_bars_invert_the_skeleton_tokens()
    {
        Assert.Equal((CdsColorKeys.SkeletonBackground, CdsColorKeys.SkeletonElement), CdsDataTableSkeletonTokens.BarColors(false));
        Assert.Equal((CdsColorKeys.SkeletonElement, CdsColorKeys.SkeletonBackground), CdsDataTableSkeletonTokens.BarColors(true));
    }

    [Fact]
    public void Rows_are_layer_01_and_zebra_alternates_layer_accent()
    {
        Assert.Equal(CdsColorKeys.Layer01, CdsDataTableSkeletonTokens.RowFill(1, false));
        Assert.Equal(CdsColorKeys.Layer01, CdsDataTableSkeletonTokens.RowFill(0, true));
        Assert.Equal(CdsColorKeys.LayerAccent01, CdsDataTableSkeletonTokens.RowFill(1, true));
        Assert.Equal(CdsColorKeys.BorderSubtle01, CdsDataTableSkeletonTokens.RowRule(0, false));
        Assert.Equal(CdsColorKeys.LayerAccent01, CdsDataTableSkeletonTokens.RowRule(1, true));
    }

    [Fact]
    public void Defaults_and_every_property_without_a_platform()
    {
        var skeleton = new CdsDataTableSkeleton();
        Assert.Equal(5, skeleton.RowCount);
        Assert.Equal(5, skeleton.ColumnCount);
        Assert.True(skeleton.ShowHeader);
        Assert.True(skeleton.ShowToolbar);
        Assert.False(skeleton.UseZebraStyles);
        skeleton.RowCount = 4;
        skeleton.ColumnCount = 3;
        skeleton.ShowHeader = false;
        skeleton.ShowToolbar = false;
        skeleton.UseZebraStyles = true;
        skeleton.Label = "Clusters (loading)";
        skeleton.Headers.Add("Name");
        skeleton.Headers.Add("Status");
        Assert.Equal(2, skeleton.Headers.Count);
    }

    static int BarsOf(CdsDataTableSkeleton skeleton) => skeleton.ShapesAt(800).Count(s => s.IsBar);

    [Fact]
    public void The_whole_table_is_one_drawn_view_with_a_bar_per_part()
    {
        var skeleton = new CdsDataTableSkeleton { RowCount = 3, ColumnCount = 4 };
        Assert.Single(skeleton.GetVisualTreeDescendants().OfType<GraphicsView>());
        // Title and description, the toolbar button, 4 header bars and 3 rows of 4 cell bars.
        Assert.Equal(2 + 1 + 4 + 12, BarsOf(skeleton));

        skeleton.Headers.Add("Name");
        Assert.Equal(2 + 1 + 3 + 12, BarsOf(skeleton));
        Assert.IsType<CdsText>(Assert.Single(skeleton.Labels!.Children));

        skeleton.ShowHeader = false;
        skeleton.ShowToolbar = false;
        Assert.Equal(3 + 12, BarsOf(skeleton));
        Assert.Equal(0, skeleton.Labels!.Margin.Top);
    }

    [Fact]
    public void Rows_are_48_high_and_bars_sit_16_into_their_cell_centred()
    {
        Assert.Equal(88 + 48 + 4 * 48, DataTableSkeletonModel.Height(3, showHeader: true, showToolbar: true));
        var shapes = DataTableSkeletonModel.Shapes(800, 1, 4, 0, showHeader: false, showToolbar: false, zebra: false);
        var body = shapes.Where(s => s.IsBar && !s.Inverted).ToList();
        Assert.Equal([16d, 216d, 416d, 616d], body.Select(b => b.Rect.X));
        Assert.All(body, b => Assert.Equal(new Rect(b.Rect.X, 48 + 16, 64, 16), b.Rect));
        Assert.All(shapes.Where(s => s.Inverted), b => Assert.Equal(16, b.Rect.Y));
        var rule = Assert.Single(shapes, s => s.FillKey == CdsColorKeys.BorderSubtle01);
        Assert.Equal(new Rect(0, 95, 800, 1), rule.Rect);
    }

    [Fact]
    public void The_toolbar_button_sits_at_the_end_and_zebra_rows_alternate()
    {
        var shapes = DataTableSkeletonModel.Shapes(600, 2, 2, 0, showHeader: false, showToolbar: true, zebra: true);
        Assert.Contains(shapes, s => s.IsBar && s.Rect == new Rect(450, 0, 150, 48));
        Assert.Equal([CdsColorKeys.Layer01, CdsColorKeys.LayerAccent01],
            shapes.Where(s => s.Rect.Height == 48 && s.Rect.Width == 600 && s.Rect.Y >= 96).Select(s => s.FillKey));
    }

    [Fact]
    public void Counts_are_coerced_to_sane_values()
    {
        var skeleton = new CdsDataTableSkeleton { RowCount = -3, ColumnCount = 0 };
        Assert.Equal(0, skeleton.RowCount);
        Assert.Equal(1, skeleton.ColumnCount);
    }

    [Fact]
    public void A_column_narrower_than_a_bar_and_its_padding_shrinks_the_bar()
    {
        var bars = DataTableSkeletonModel.Shapes(4 * 62, 1, 4, 0, showHeader: false, showToolbar: false, zebra: false).Where(s => s.IsBar);
        Assert.All(bars, b => Assert.Equal(30, b.Rect.Width));
    }

    [Theory]
    [InlineData(96, 200, 96)] // room to spare: the bar and its padding
    [InlineData(96, 62, 62)]  // a column narrower than the bar: the bar shrinks to its cell
    [InlineData(96, double.PositiveInfinity, 96)]
    public void A_bar_never_measures_wider_than_its_cell(double measured, double constraint, double expected) =>
        Assert.Equal(expected, SkeletonBarModel.Fit(new Size(measured, 16), constraint).Width);
}
