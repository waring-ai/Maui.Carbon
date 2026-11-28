namespace Maui.Carbon;

/// <summary>The skeleton sweep (Carbon's <c>cds--skeleton</c> keyframes, 3s loop), as pure math.</summary>
internal static class ShimmerModel
{
    /// <summary>Loop length in milliseconds.</summary>
    public const uint LoopMilliseconds = 3000;

    /// <summary>
    /// The element's state at a phase (0 to 1): horizontal scale of the band, whether it grows from the start edge
    /// (otherwise the end edge), and its opacity.
    /// </summary>
    public static (double Scale, bool FromStart, double Opacity) At(double phase)
    {
        phase -= Math.Floor(phase);
        double scale;
        bool fromStart;
        if (phase < 0.20) { scale = Ease(phase / 0.20); fromStart = true; }
        else if (phase < 0.28) { scale = 1; fromStart = false; }
        else if (phase < 0.51) { scale = 1 - Ease((phase - 0.28) / 0.23); fromStart = false; }
        else if (phase < 0.58) { scale = 0; fromStart = false; }
        else if (phase < 0.82) { scale = Ease((phase - 0.58) / 0.24); fromStart = false; }
        else if (phase < 0.83) { scale = 1; fromStart = true; }
        else if (phase < 0.96) { scale = 1 - Ease((phase - 0.83) / 0.13); fromStart = true; }
        else { scale = 0; fromStart = true; }

        // Opacity rises from 0.3 to 1 over the first 20% and falls back to 0.3 by the end of the loop.
        var opacity = phase < 0.20 ? 0.3 + 0.7 * Ease(phase / 0.20) : 1 - 0.7 * Ease((phase - 0.20) / 0.80);
        return (scale, fromStart, opacity);
    }

    /// <summary>The CSS <c>ease-in-out</c> curve approximated by a smoothstep.</summary>
    public static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}

/// <summary>
/// A view that draws skeleton shapes swept by the shimmer: any number of bars and fills in one native view, where a bar
/// built from views costs three (a clipping container, the fill and the band) and one property update per bar on every
/// animation frame. The shared loop sets the phase and the view redraws. Static at rest phase under reduced motion, not
/// interactive, and not in the accessibility tree (a skeleton is decorative).
/// </summary>
internal abstract class CdsSkeletonCanvas : GraphicsView, IDrawable
{
    public static readonly BindableProperty SkeletonBackgroundProperty = BindableProperty.Create(
        nameof(SkeletonBackground), typeof(Color), typeof(CdsSkeletonCanvas), null, propertyChanged: Redraw);

    public static readonly BindableProperty SkeletonElementProperty = BindableProperty.Create(
        nameof(SkeletonElement), typeof(Color), typeof(CdsSkeletonCanvas), null, propertyChanged: Redraw);

    /// <summary>The width and height a canvas without a size request asks for (a BoxView's, which the view-built bars had).</summary>
    protected const double DefaultSize = 40;

    const string AnimationName = "cds-shimmer";
    const double RestPhase = 0.2;
    double _phase = RestPhase;

    protected CdsSkeletonCanvas()
    {
        Drawable = new CdsWeakDrawable(this);
        BackgroundColor = Colors.Transparent;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
        CdsTokens.SetColor(this, SkeletonBackgroundProperty, CdsColorKeys.SkeletonBackground);
        CdsTokens.SetColor(this, SkeletonElementProperty, CdsColorKeys.SkeletonElement);
        Loaded += (_, _) => CdsLoop.Start(this, AnimationName, OnPhase, RestPhase, ShimmerModel.LoopMilliseconds);
        Unloaded += (_, _) => CdsLoop.Stop(this, AnimationName);
    }

    public Color? SkeletonBackground
    {
        get => (Color?)GetValue(SkeletonBackgroundProperty);
        set => SetValue(SkeletonBackgroundProperty, value);
    }

    public Color? SkeletonElement
    {
        get => (Color?)GetValue(SkeletonElementProperty);
        set => SetValue(SkeletonElementProperty, value);
    }

    void OnPhase(double phase)
    {
        _phase = phase;
        Invalidate();
    }

    /// <summary>The size asked for when no request is set, within <paramref name="widthConstraint"/>.</summary>
    protected virtual Size Unrequested(double widthConstraint) => new(DefaultSize, DefaultSize);

    /// <inheritdoc/>
    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        // A GraphicsView's own measure asks the platform view, which has no content size; size like the bars it replaces.
        var margin = Margin;
        var width = Math.Max(0, widthConstraint - margin.HorizontalThickness);
        var height = Math.Max(0, heightConstraint - margin.VerticalThickness);
        var fallback = Unrequested(width);
        var size = new Size(
            Math.Min(WidthRequest >= 0 ? WidthRequest : fallback.Width, width),
            Math.Min(HeightRequest >= 0 ? HeightRequest : fallback.Height, height));
        return new Size(size.Width + margin.HorizontalThickness, size.Height + margin.VerticalThickness);
    }

    void IDrawable.Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (SkeletonBackground is not { } background || SkeletonElement is not { } element || Width <= 0 || Height <= 0) return;
        Paint(canvas, new SizeF((float)Width, (float)Height), new ShimmerPaint(background, element, ShimmerModel.At(_phase)));
    }

    /// <summary>Draws the skeleton at <paramref name="size"/>; <paramref name="paint"/> draws its bars at the current phase.</summary>
    protected abstract void Paint(ICanvas canvas, SizeF size, ShimmerPaint paint);

    protected static void Redraw(BindableObject b, object? o, object? n) => ((CdsSkeletonCanvas)b).Invalidate();
}

/// <summary>Draws skeleton bars at one phase of the sweep.</summary>
internal readonly record struct ShimmerPaint(Color Background, Color Element, (double Scale, bool FromStart, double Opacity) State)
{
    /// <summary>
    /// A bar: the base fill and the band sweeping over it. <paramref name="inverted"/> swaps the tokens (data table header
    /// bars sit on <c>skeleton-element</c> and sweep in <c>skeleton-background</c>).
    /// </summary>
    public void Bar(ICanvas canvas, RectF bar, bool inverted = false)
    {
        if (bar.Width <= 0 || bar.Height <= 0) return;
        var (fill, band) = inverted ? (Element, Background) : (Background, Element);
        canvas.FillColor = fill;
        canvas.FillRectangle(bar);
        if (State.Scale <= 0.001) return;
        var width = (float)(bar.Width * State.Scale);
        canvas.FillColor = band.WithAlpha((float)(band.Alpha * State.Opacity));
        canvas.FillRectangle(State.FromStart ? bar.X : bar.Right - width, bar.Y, width, bar.Height);
    }
}

/// <summary>
/// The shared skeleton block: a <c>skeleton-background</c> fill with a <c>skeleton-element</c> band that sweeps across
/// it. Static (the band fills the block) when motion is reduced. Decorative: not in the accessibility tree.
/// </summary>
internal sealed class CdsShimmerView : CdsSkeletonCanvas
{
    protected override void Paint(ICanvas canvas, SizeF size, ShimmerPaint paint) =>
        paint.Bar(canvas, new RectF(0, 0, size.Width, size.Height));
}

/// <summary>The lines of a <see cref="CdsSkeletonText"/>, drawn as one view: bars of a fraction of the width, 8 apart.</summary>
internal sealed class CdsShimmerLines : CdsSkeletonCanvas
{
    IReadOnlyList<double> _fractions = [1.0];
    double _lineHeight = 16;

    /// <summary>Sets the lines (fractions of the width) and their height; the view's height follows.</summary>
    public void SetLines(IReadOnlyList<double> fractions, double lineHeight)
    {
        _fractions = fractions;
        _lineHeight = lineHeight;
        HeightRequest = SkeletonTextModel.Height(fractions.Count, lineHeight);
        Invalidate();
    }

    protected override void Paint(ICanvas canvas, SizeF size, ShimmerPaint paint)
    {
        for (var i = 0; i < _fractions.Count; i++)
        {
            var y = (float)(i * (_lineHeight + SkeletonTextModel.LineSpacing));
            paint.Bar(canvas, new RectF(0, y, (float)(size.Width * _fractions[i]), (float)_lineHeight));
        }
    }
}
