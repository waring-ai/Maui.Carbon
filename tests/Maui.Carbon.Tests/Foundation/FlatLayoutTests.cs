namespace Maui.Carbon.Tests.Foundation;

/// <summary>
/// Layouts nested in a flat chrome: on iOS and Mac Catalyst a layout the control built, that needs nothing of a native view,
/// gets a handler with no view (CdsFlatLayoutHandler). These tests cover which layouts qualify and that such a layout is
/// measured as MAUI's layout handler measures one.
/// </summary>
public class FlatLayoutTests
{
    sealed class Fixed(double width, double height) : View
    {
        protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => new(width, height);
    }

    sealed class Probe : CdsControl
    {
        public void Flat(View chrome) => SetChrome(chrome);
    }

    static (Probe Probe, VerticalStackLayout Root, HorizontalStackLayout Nested) Built()
    {
        var nested = new HorizontalStackLayout { new Fixed(10, 10) };
        var root = new VerticalStackLayout { nested };
        var probe = new Probe();
        probe.Flat(root);
        return (probe, root, nested);
    }

    [Fact]
    public void A_layout_in_a_controls_first_chrome_can_be_flat()
    {
        var (_, _, nested) = Built();
        Assert.True(CdsControl.CanBeFlatNested(nested));
    }

    [Fact]
    public void A_layout_added_after_the_first_chrome_keeps_its_view()
    {
        var (_, root, _) = Built();
        var later = new HorizontalStackLayout();
        root.Add(later);
        Assert.False(CdsControl.CanBeFlatNested(later));
    }

    [Fact]
    public void App_content_inside_a_nested_control_is_not_the_outer_controls()
    {
        // The inner control's body, given app content after it built its chrome, is there when the outer control builds its own.
        var inner = new Probe();
        var body = new VerticalStackLayout();
        inner.Flat(body);
        var appContent = new HorizontalStackLayout { new Fixed(1, 1) };
        body.Add(appContent);
        new Probe().Flat(new VerticalStackLayout { inner });
        Assert.False(CdsControl.CanBeFlatNested(appContent));
    }

    [Fact]
    public void A_layout_inside_a_flat_border_is_the_controls()
    {
        var nested = new HorizontalStackLayout();
        var border = new Border { Content = new VerticalStackLayout { nested } };
        new Probe().Flat(border);
        Assert.True(CdsControl.CanBeFlatNested(nested));
    }

    [Fact]
    public void Input_transparency_and_disabled_state_leave_a_layout_flat()
    {
        var (_, _, nested) = Built();
        nested.InputTransparent = true;
        nested.IsEnabled = false;
        Assert.True(CdsControl.CanBeFlatNested(nested));
    }

    public static TheoryData<string> NeedsAView => new()
    {
        "background", "backgroundColor", "opacity", "clip", "clippedToBounds", "hidden", "translation", "scale", "rotation",
        "automationId", "semanticDescription", "heading", "tooltip", "gesture", "shadow", "loaded", "unloaded", "groupName",
    };

    [Theory]
    [MemberData(nameof(NeedsAView))]
    public void A_layout_that_needs_its_view_keeps_it(string what)
    {
        var (_, _, nested) = Built();
        switch (what)
        {
            case "background": nested.Background = Brush.Red; break;
            case "backgroundColor": nested.BackgroundColor = Colors.Red; break;
            case "opacity": nested.Opacity = 0.5; break;
            case "clip": nested.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry(new Rect(0, 0, 1, 1)); break;
            case "clippedToBounds": nested.IsClippedToBounds = true; break;
            case "hidden": nested.IsVisible = false; break;
            case "translation": nested.TranslationY = 1; break;
            case "scale": nested.Scale = 2; break;
            case "rotation": nested.Rotation = 90; break;
            case "automationId": nested.AutomationId = "row"; break;
            case "semanticDescription": SemanticProperties.SetDescription(nested, "row"); break;
            case "heading": SemanticProperties.SetHeadingLevel(nested, SemanticHeadingLevel.Level1); break;
            case "tooltip": ToolTipProperties.SetText(nested, "tip"); break;
            case "gesture": nested.GestureRecognizers.Add(new TapGestureRecognizer()); break;
            case "shadow": nested.Shadow = new Shadow(); break;
            case "loaded": nested.Loaded += (_, _) => { }; break;
            case "unloaded": nested.Unloaded += (_, _) => { }; break;
            case "groupName": CdsSemantics.SetGroupName(nested, "group"); break;
        }
        Assert.False(CdsControl.CanBeFlatNested(nested));
        Assert.True(what is "loaded" or "unloaded" or "gesture" || CdsControl.AffectsFlatNested(PropertyOf(what)), $"{what} is not watched");
    }

    static string PropertyOf(string what) => what switch
    {
        "background" => VisualElement.BackgroundProperty.PropertyName,
        "backgroundColor" => VisualElement.BackgroundColorProperty.PropertyName,
        "opacity" => VisualElement.OpacityProperty.PropertyName,
        "clip" => VisualElement.ClipProperty.PropertyName,
        "clippedToBounds" => Layout.IsClippedToBoundsProperty.PropertyName,
        "hidden" => VisualElement.IsVisibleProperty.PropertyName,
        "translation" => VisualElement.TranslationYProperty.PropertyName,
        "scale" => VisualElement.ScaleProperty.PropertyName,
        "rotation" => VisualElement.RotationProperty.PropertyName,
        "automationId" => Element.AutomationIdProperty.PropertyName,
        "semanticDescription" => SemanticProperties.DescriptionProperty.PropertyName,
        "heading" => SemanticProperties.HeadingLevelProperty.PropertyName,
        "tooltip" => ToolTipProperties.TextProperty.PropertyName,
        "shadow" => VisualElement.ShadowProperty.PropertyName,
        "groupName" => CdsSemantics.GroupNameProperty.PropertyName,
        _ => what,
    };

    [Fact]
    public void The_loaded_handler_fields_exist_in_this_MAUI()
    {
        Assert.NotNull(CdsControl.LoadedField);
        Assert.NotNull(CdsControl.UnloadedField);
    }

    [Fact]
    public void A_flat_layout_is_measured_as_its_handler_would_measure_it()
    {
        var layout = new HorizontalStackLayout { Spacing = 4, MinimumHeightRequest = 30, MaximumWidthRequest = 50 };
        layout.Add(new Fixed(40, 10));
        layout.Add(new Fixed(40, 10));

        var size = CdsControl.MeasureLayoutLikeHandler(layout, 400, 200, out var measuredFor);

        // The maximum width bounds the constraint; the minimum height raises the result.
        Assert.Equal(new Size(50, 200), measuredFor);
        Assert.Equal(new Size(50, 30), size);
    }

    [Fact]
    public void A_flat_layouts_explicit_size_is_its_constraint_and_its_size()
    {
        var layout = new HorizontalStackLayout { WidthRequest = 30, HeightRequest = 12 };
        layout.Add(new Fixed(40, 10));

        var size = CdsControl.MeasureLayoutLikeHandler(layout, 400, double.PositiveInfinity, out var measuredFor);

        Assert.Equal(new Size(30, 12), measuredFor);
        Assert.Equal(new Size(30, 12), size);
    }
}
