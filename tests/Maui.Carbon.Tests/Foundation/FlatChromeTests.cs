namespace Maui.Carbon.Tests.Foundation;

/// <summary>
/// A flat chrome (<c>CdsControl.SetChrome</c> of a layout that draws nothing) has no native view or handler of its own: on iOS and Mac Catalyst the
/// control's view hosts its children. The control measures it and arranges its children at the chrome's place in the
/// control, which is what a handler-less layout in these tests exercises.
/// </summary>
public class FlatChromeTests
{
    sealed class Fixed(double width, double height) : View
    {
        protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => new(width, height);
    }

    sealed class MeasuredItself : Grid
    {
        protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => new(10, 10);
    }

    sealed class Probe : CdsControl
    {
        public void Flat(Layout chrome) => SetChrome(chrome);

        public void Native(View chrome) => SetNativeChrome(chrome);
    }

    [Fact]
    public void A_flat_chrome_is_measured_as_its_children_plus_the_controls_padding_and_its_margin()
    {
        var probe = new Probe { Padding = new Thickness(4, 2) };
        var row = new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(1, 0, 1, 0) };
        row.Add(new Fixed(16, 16));
        row.Add(new Fixed(50, 18));
        probe.Flat(row);

        Assert.Same(row, probe.FlatChrome);
        var size = ((ICrossPlatformLayout)probe).CrossPlatformMeasure(400, double.PositiveInfinity);
        Assert.Equal(new Size(16 + 8 + 50 + 8 + 2, 18 + 4), size);
    }

    [Fact]
    public void A_flat_chromes_children_are_arranged_in_the_controls_coordinates()
    {
        var probe = new Probe { Padding = new Thickness(4, 2) };
        var row = new HorizontalStackLayout { Spacing = 8 };
        var glyph = new Fixed(16, 16);
        var label = new Fixed(50, 18);
        row.Add(glyph);
        row.Add(label);
        probe.Flat(row);

        var size = ((ICrossPlatformLayout)probe).CrossPlatformMeasure(400, double.PositiveInfinity);
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(Point.Zero, size));

        // The chrome sits inside the padding; its children are placed where they appear in the control's view.
        Assert.Equal(new Rect(4, 2, 74, 18), row.Frame);
        Assert.Equal(new Rect(4, 2, 16, 18), glyph.Frame);
        Assert.Equal(new Rect(28, 2, 50, 18), label.Frame);
    }

    [Fact]
    public void A_chrome_arranged_wider_than_it_was_measured_is_measured_again_for_its_width()
    {
        var probe = new Probe();
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        var fill = new Fixed(10, 10);
        var end = new Fixed(20, 10);
        grid.Add(fill, 0, 0);
        grid.Add(end, 1, 0);
        probe.Flat(grid);

        ((ICrossPlatformLayout)probe).CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity);
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(0, 0, 200, 10));

        Assert.Equal(new Rect(180, 0, 20, 10), end.Frame);
    }

    [Fact]
    public void A_native_chrome_ends_the_flat_one()
    {
        var probe = new Probe();
        probe.Flat(new HorizontalStackLayout());
        Assert.NotNull(probe.FlatChrome);
        probe.Native(new Grid());
        Assert.Null(probe.FlatChrome);
    }

    public static TheoryData<string, Action<Grid>> NativeOnly => new()
    {
        { "gradient", g => g.Background = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]) },
        { "opacity", g => g.Opacity = 0.5 },
        { "hidden", g => g.IsVisible = false },
        { "transform", g => g.TranslationX = 4 },
        { "input", g => g.InputTransparent = true },
        { "gesture", g => g.GestureRecognizers.Add(new TapGestureRecognizer()) },
        { "semantics", g => SemanticProperties.SetDescription(g, "Steps") },
        { "group", g => CdsSemantics.SetGroupName(g, "Filters") },
    };

    [Theory]
    [MemberData(nameof(NativeOnly))]
    public void A_layout_that_needs_a_view_of_its_own_is_not_flat(string what, Action<Grid> give)
    {
        var grid = new Grid();
        give(grid);
        var probe = new Probe();
        probe.Flat(grid);
        Assert.True(probe.FlatChrome is null, what);
    }

    [Theory]
    [MemberData(nameof(NativeOnly))]
    public void A_flat_chrome_given_what_needs_a_view_of_its_own_stops_being_flat(string what, Action<Grid> give)
    {
        var grid = new Grid();
        grid.Add(new Fixed(10, 10));
        var probe = new Probe();
        probe.Flat(grid);
        Assert.NotNull(probe.FlatChrome);
        give(grid);
        Assert.True(probe.FlatChrome is null, what);
        // Measured as any content again (zero without a handler in these tests).
        Assert.Equal(Size.Zero, ((ICrossPlatformLayout)probe).CrossPlatformMeasure(100, 100));
    }

    [Fact]
    public void A_flat_chromes_size_requests_are_applied_as_its_handler_would()
    {
        var probe = new Probe { Padding = new Thickness(2) };
        var grid = new Grid { HeightRequest = 40, MinimumWidthRequest = 30 };
        var child = new Fixed(10, 10);
        grid.Add(child);
        probe.Flat(grid);
        Assert.NotNull(probe.FlatChrome);

        Assert.Equal(new Size(34, 44), ((ICrossPlatformLayout)probe).CrossPlatformMeasure(200, double.PositiveInfinity));
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(0, 0, 200, 44));
        Assert.Equal(new Rect(2, 2, 196, 40), grid.Frame);
    }

    [Fact]
    public void A_flat_chrome_with_a_maximum_width_is_framed_within_it_and_centered()
    {
        var probe = new Probe();
        var stack = new VerticalStackLayout { MaximumWidthRequest = 100 };
        var child = new Fixed(10, 10) { HorizontalOptions = LayoutOptions.Fill };
        stack.Add(child);
        probe.Flat(stack);

        // As MAUI: the stack measures as wide as its content; the frame applies the maximum and centers it.
        Assert.Equal(10, ((ICrossPlatformLayout)probe).CrossPlatformMeasure(400, double.PositiveInfinity).Width);
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(0, 0, 400, 10));
        Assert.Equal(new Rect(150, 0, 100, 10), stack.Frame);
        Assert.Equal(new Rect(150, 0, 100, 10), child.Frame);
    }

    [Fact]
    public void A_start_aligned_flat_chrome_is_as_wide_as_its_children()
    {
        var probe = new Probe();
        var row = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 6, 0) };
        row.Add(new Fixed(20, 10));
        probe.Flat(row);

        ((ICrossPlatformLayout)probe).CrossPlatformMeasure(200, double.PositiveInfinity);
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(0, 0, 200, 10));
        Assert.Equal(new Rect(174, 0, 20, 10), row.Frame);
    }

    [Fact]
    public void Resizing_a_flat_chrome_invalidates_the_controls_measure()
    {
        var probe = new Probe();
        var grid = new Grid();
        grid.Add(new Fixed(10, 10));
        probe.Flat(grid);
        var invalidated = 0;
        probe.MeasureInvalidated += (_, _) => invalidated++;
        grid.HeightRequest = 50;
        Assert.True(invalidated > 0);
        Assert.NotNull(probe.FlatChrome);
    }

    [Fact]
    public void A_solid_background_stays_flat_for_the_controls_view_to_draw()
    {
        var probe = new Probe();
        var grid = new Grid { BackgroundColor = Colors.Red };
        probe.Flat(grid);
        Assert.NotNull(probe.FlatChrome);
        Assert.Equal(Colors.Red, CdsControl.FlatBackground(grid));

        // As MAUI: a brush wins over the color.
        grid.Background = new SolidColorBrush(Colors.Blue);
        Assert.NotNull(probe.FlatChrome);
        Assert.Equal(Colors.Blue, CdsControl.FlatBackground(grid));
        grid.Background = null;
        grid.BackgroundColor = null;
        Assert.Null(CdsControl.FlatBackground(grid));
    }

    [Fact]
    public void Only_layouts_measured_by_their_manager_alone_are_flat()
    {
        var probe = new Probe();
        probe.Flat(new MeasuredItself());
        Assert.Null(probe.FlatChrome);
        probe.Flat(new CdsMaxWidthBox());
        Assert.NotNull(probe.FlatChrome);
        probe.Flat(new CdsFieldChrome());
        Assert.NotNull(probe.FlatChrome);
    }

    [Fact]
    public void Geometry_counts_a_flat_chromes_offset_once()
    {
        var probe = new Probe { Padding = new Thickness(4, 2) };
        var row = new HorizontalStackLayout { Spacing = 8 };
        var label = new Fixed(50, 18);
        row.Add(new Fixed(16, 16));
        row.Add(label);
        probe.Flat(row);
        var size = ((ICrossPlatformLayout)probe).CrossPlatformMeasure(400, double.PositiveInfinity);
        ((ICrossPlatformLayout)probe).CrossPlatformArrange(new Rect(Point.Zero, size));

        Assert.Equal(new Rect(28, 2, 50, 18), CdsGeometry.GetBoundsRelativeTo(label, probe));
        Assert.Equal(new Rect(4, 2, 74, 18), CdsGeometry.GetBoundsRelativeTo(row, probe));
    }

    [Fact]
    public void Charts_keep_a_native_root()
    {
        Assert.Null(new CdsLineChart().FlatChrome);
    }

    [Fact]
    public void Indicators_use_a_flat_chrome()
    {
        Assert.NotNull(new CdsIconIndicator(CdsIconIndicatorKind.Failed, "Failed").FlatChrome);
        Assert.NotNull(new CdsShapeIndicator().FlatChrome);
    }
}
