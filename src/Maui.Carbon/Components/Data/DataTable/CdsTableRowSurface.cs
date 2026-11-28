namespace Maui.Carbon;

/// <summary>
/// A table row's fill and its 1px rule along the bottom edge, drawn in one view: a row used to carry a BoxView for each,
/// and every view is a native view (layout, memory and creation time in every row of every table). It measures like the
/// BoxView fill it replaces, so rows keep their heights.
/// </summary>
internal sealed class CdsTableRowSurface : GraphicsView, IDrawable
{
    /// <summary>Bindable property for <see cref="Color"/>.</summary>
    public static readonly BindableProperty ColorProperty = BindableProperty.Create(
        nameof(Color), typeof(Color), typeof(CdsTableRowSurface), null, propertyChanged: static (b, _, _) => ((CdsTableRowSurface)b).Invalidate());

    /// <summary>Bindable property for <see cref="RuleColor"/>.</summary>
    public static readonly BindableProperty RuleColorProperty = BindableProperty.Create(
        nameof(RuleColor), typeof(Color), typeof(CdsTableRowSurface), null, propertyChanged: static (b, _, _) => ((CdsTableRowSurface)b).Invalidate());

    /// <summary>The size a BoxView measures to without a size request.</summary>
    const double DefaultSize = 40;

    public CdsTableRowSurface()
    {
        Drawable = new CdsWeakDrawable(this);
        InputTransparent = true;
    }

    /// <summary>The row fill.</summary>
    public Color? Color
    {
        get => (Color?)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>The 1px rule along the bottom edge.</summary>
    public Color? RuleColor
    {
        get => (Color?)GetValue(RuleColorProperty);
        set => SetValue(RuleColorProperty, value);
    }

    /// <inheritdoc/>
    public void Draw(ICanvas canvas, RectF rect)
    {
        if (Color is { Alpha: > 0 } fill)
        {
            canvas.FillColor = fill;
            canvas.FillRectangle(rect);
        }
        if (RuleColor is { Alpha: > 0 } rule && rect.Height >= 1)
        {
            canvas.FillColor = rule;
            canvas.FillRectangle(rect.X, rect.Bottom - 1, rect.Width, 1);
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        // A GraphicsView's own measure asks the platform view, which has no content size: size like the BoxView it replaces.
        var width = WidthRequest >= 0 ? WidthRequest : DefaultSize;
        var height = HeightRequest >= 0 ? HeightRequest : DefaultSize;
        width = Math.Max(width, MinimumWidthRequest >= 0 ? MinimumWidthRequest : 0);
        height = Math.Max(height, MinimumHeightRequest >= 0 ? MinimumHeightRequest : 0);
        return new Size(Math.Min(width, widthConstraint), Math.Min(height, heightConstraint));
    }
}
