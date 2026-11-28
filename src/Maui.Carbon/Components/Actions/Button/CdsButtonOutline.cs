namespace Maui.Carbon;

/// <summary>
/// The 1px outline of a button face, stroked on the edges of its box (Carbon's <c>border: 1px solid</c> with
/// <c>box-sizing: border-box</c>). A <see cref="Border"/> stroke cannot be used: on Mac Catalyst it is painted half a
/// point inside its frame, so the outline sat inside the 48pt box. Place it in the same grid cell as the face, above the
/// fill and below the focus ring.
/// </summary>
/// <remarks>
/// It draws itself, one native view, rather than laying four 1px views on the edges: every outlined button, icon button
/// and menu trigger has one, and on Mac Catalyst each native view costs load time and memory.
/// </remarks>
internal sealed class CdsButtonOutline : GraphicsView, IDrawable
{
    /// <summary>Bindable property for <see cref="Color"/>.</summary>
    public static readonly BindableProperty ColorProperty = BindableProperty.Create(
        nameof(Color), typeof(Color), typeof(CdsButtonOutline), null,
        propertyChanged: static (b, _, n) => ((CdsButtonOutline)b).OnColorChanged(n as Color));

    /// <summary>The stroke width, in points.</summary>
    internal const float Thickness = 1;

    /// <summary>Creates an outline with no color (hidden).</summary>
    public CdsButtonOutline()
    {
        Drawable = new CdsWeakDrawable(this);
        BackgroundColor = Colors.Transparent;
        InputTransparent = true;
        IsVisible = false;
        AutomationProperties.SetExcludedWithChildren(this, true);
    }

    /// <summary>The outline color; <c>null</c> or transparent hides it.</summary>
    public Color? Color
    {
        get => (Color?)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>The rectangle the stroke is centered on: half the stroke inside each edge, so it covers exactly the outer point of the box.</summary>
    internal static RectF StrokeRect(RectF bounds) =>
        new(bounds.X + Thickness / 2, bounds.Y + Thickness / 2, bounds.Width - Thickness, bounds.Height - Thickness);

    void IDrawable.Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Color is not { Alpha: > 0 } color || Width <= Thickness || Height <= Thickness) return;
        canvas.StrokeColor = color;
        canvas.StrokeSize = Thickness;
        canvas.DrawRectangle(StrokeRect(new RectF(0, 0, (float)Width, (float)Height)));
    }

    /// <inheritdoc/>
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        Invalidate();
    }

    void OnColorChanged(Color? color)
    {
        IsVisible = color is { Alpha: > 0 };
        Invalidate();
    }
}
