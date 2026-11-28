using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Maui.Carbon;

/// <summary>Measurements and tokens of <see cref="CdsDataTableSkeleton"/> (from <c>data-table/skeleton</c>).</summary>
public static class CdsDataTableSkeletonTokens
{
    /// <summary>Width of a cell and header bar: 64.</summary>
    public const double BarWidth = 64;

    /// <summary>Height of a cell and header bar: 16.</summary>
    public const double BarHeight = 16;

    /// <summary>Title bar: 120 by 24.</summary>
    public static (double Width, double Height) TitleBar => (120, 24);

    /// <summary>Description bar: 160 by 16, 8 below the title.</summary>
    public static (double Width, double Height) DescriptionBar => (160, 16);

    /// <summary>Width of the toolbar's button skeleton: 150.</summary>
    public const double ToolbarButtonWidth = 150;

    /// <summary>Row, header and toolbar height: 48.</summary>
    public const double RowHeight = CdsSizing.Large;

    /// <summary>The fill of a body row: <c>layer-01</c>, or <c>layer-accent-01</c> on every second row when zebra.</summary>
    public static string RowFill(int rowIndex, bool zebra) => zebra && rowIndex % 2 == 1 ? CdsColorKeys.LayerAccent01 : CdsColorKeys.Layer01;

    /// <summary>The 1px divider under a row: <c>border-subtle-01</c>, or the row's own fill when zebra (no visible rule).</summary>
    public static string RowRule(int rowIndex, bool zebra) => zebra ? RowFill(rowIndex, true) : CdsColorKeys.BorderSubtle01;

    /// <summary>Header bars invert the shimmer tokens: they sit on <c>skeleton-element</c> and sweep in <c>skeleton-background</c>.</summary>
    public static (string Base, string Band) BarColors(bool inverted) =>
        inverted ? (CdsColorKeys.SkeletonElement, CdsColorKeys.SkeletonBackground) : (CdsColorKeys.SkeletonBackground, CdsColorKeys.SkeletonElement);
}

/// <summary>Pure sizing of a skeleton bar.</summary>
internal static class SkeletonBarModel
{
    /// <summary>The measured size of a bar, no wider than <paramref name="widthConstraint"/> (its cell, padding included).</summary>
    public static Size Fit(Size measured, double widthConstraint) =>
        double.IsFinite(widthConstraint) && measured.Width > widthConstraint
            ? new Size(Math.Max(0, widthConstraint), measured.Height)
            : measured;
}

/// <summary>The layout of <see cref="CdsDataTableSkeleton"/> (pure, tested): its fills and bars at a width.</summary>
internal static class DataTableSkeletonModel
{
    /// <summary>
    /// A fill in token <see cref="FillKey"/>, or (when it is null) a skeleton bar, <see cref="Inverted"/> for header bars.
    /// </summary>
    public readonly record struct Shape(Rect Rect, string? FillKey, bool Inverted = false)
    {
        public bool IsBar => FillKey is null;
    }

    /// <summary>The title block: 16 above, the 24 title bar, 8, the 16 description bar and 24 below.</summary>
    public const double TitleBlockHeight = CdsSpacing.Spacing05 + 24 + CdsSpacing.Spacing03 + 16 + CdsSpacing.Spacing06;

    /// <summary>Where the column header row starts.</summary>
    public static double HeaderRowTop(bool showHeader, bool showToolbar) =>
        (showHeader ? TitleBlockHeight : 0) + (showToolbar ? CdsDataTableSkeletonTokens.RowHeight : 0);

    /// <summary>The whole skeleton's height.</summary>
    public static double Height(int rows, bool showHeader, bool showToolbar) =>
        HeaderRowTop(showHeader, showToolbar) + (rows + 1) * CdsDataTableSkeletonTokens.RowHeight;

    /// <summary>
    /// The shapes at <paramref name="width"/>, back to front. Columns share the width; the first
    /// <paramref name="labeledColumns"/> show their real header text instead of a header bar. A cell bar is 64 wide with
    /// 16 either side, shrinking to fit a narrower column.
    /// </summary>
    public static List<Shape> Shapes(double width, int rows, int columns, int labeledColumns, bool showHeader, bool showToolbar, bool zebra)
    {
        const double pad = CdsSpacing.Spacing05;
        const double row = CdsDataTableSkeletonTokens.RowHeight;
        var shapes = new List<Shape>();
        double Fit(double bar, double room) => SkeletonBarModel.Fit(new Size(bar, 0), Math.Max(0, room)).Width;
        var y = 0d;

        if (showHeader)
        {
            shapes.Add(new(new Rect(0, y, width, TitleBlockHeight), CdsColorKeys.Layer01));
            var (titleWidth, titleHeight) = CdsDataTableSkeletonTokens.TitleBar;
            var (descriptionWidth, descriptionHeight) = CdsDataTableSkeletonTokens.DescriptionBar;
            shapes.Add(new(new Rect(pad, y + pad, Fit(titleWidth, width - 2 * pad), titleHeight), null));
            shapes.Add(new(new Rect(pad, y + pad + titleHeight + CdsSpacing.Spacing03, Fit(descriptionWidth, width - 2 * pad), descriptionHeight), null));
            y += TitleBlockHeight;
        }

        if (showToolbar)
        {
            shapes.Add(new(new Rect(0, y, width, row), CdsColorKeys.Layer01));
            var button = Fit(CdsDataTableSkeletonTokens.ToolbarButtonWidth, width);
            shapes.Add(new(new Rect(width - button, y, button, row), null));
            y += row;
        }

        var cell = width / Math.Max(1, columns);
        var cellBar = Fit(CdsDataTableSkeletonTokens.BarWidth, cell - 2 * pad);
        var barTop = (row - CdsDataTableSkeletonTokens.BarHeight) / 2;

        shapes.Add(new(new Rect(0, y, width, row), CdsColorKeys.LayerAccent01));
        for (var c = labeledColumns; c < columns; c++)
            shapes.Add(new(new Rect(c * cell + pad, y + barTop, cellBar, CdsDataTableSkeletonTokens.BarHeight), null, Inverted: true));
        y += row;

        for (var r = 0; r < rows; r++)
        {
            shapes.Add(new(new Rect(0, y, width, row), CdsDataTableSkeletonTokens.RowFill(r, zebra)));
            shapes.Add(new(new Rect(0, y + row - 1, width, 1), CdsDataTableSkeletonTokens.RowRule(r, zebra)));
            for (var c = 0; c < columns; c++)
                shapes.Add(new(new Rect(c * cell + pad, y + barTop, cellBar, CdsDataTableSkeletonTokens.BarHeight), null));
            y += row;
        }
        return shapes;
    }
}

/// <summary>A data table skeleton's fills and bars, drawn as one view.</summary>
internal sealed class CdsDataTableSkeletonCanvas : CdsSkeletonCanvas
{
    public static readonly BindableProperty Layer01Property = BindableProperty.Create(
        nameof(Layer01), typeof(Color), typeof(CdsDataTableSkeletonCanvas), null, propertyChanged: Redraw);

    public static readonly BindableProperty LayerAccent01Property = BindableProperty.Create(
        nameof(LayerAccent01), typeof(Color), typeof(CdsDataTableSkeletonCanvas), null, propertyChanged: Redraw);

    public static readonly BindableProperty BorderSubtle01Property = BindableProperty.Create(
        nameof(BorderSubtle01), typeof(Color), typeof(CdsDataTableSkeletonCanvas), null, propertyChanged: Redraw);

    Func<double, List<DataTableSkeletonModel.Shape>> _layout = static _ => [];
    double _unrequestedWidth = DefaultSize;

    public CdsDataTableSkeletonCanvas()
    {
        CdsTokens.SetColor(this, Layer01Property, CdsColorKeys.Layer01);
        CdsTokens.SetColor(this, LayerAccent01Property, CdsColorKeys.LayerAccent01);
        CdsTokens.SetColor(this, BorderSubtle01Property, CdsColorKeys.BorderSubtle01);
    }

    public Color? Layer01
    {
        get => (Color?)GetValue(Layer01Property);
        set => SetValue(Layer01Property, value);
    }

    public Color? LayerAccent01
    {
        get => (Color?)GetValue(LayerAccent01Property);
        set => SetValue(LayerAccent01Property, value);
    }

    public Color? BorderSubtle01
    {
        get => (Color?)GetValue(BorderSubtle01Property);
        set => SetValue(BorderSubtle01Property, value);
    }

    /// <summary>Sets what to draw at a width, the height, and the width to ask for without a constraint.</summary>
    public void SetLayout(Func<double, List<DataTableSkeletonModel.Shape>> layout, double height, double unrequestedWidth)
    {
        _layout = layout;
        _unrequestedWidth = unrequestedWidth;
        HeightRequest = height;
        InvalidateMeasure();
        Invalidate();
    }

    protected override Size Unrequested(double widthConstraint) =>
        new(double.IsFinite(widthConstraint) ? widthConstraint : _unrequestedWidth, DefaultSize);

    protected override void Paint(ICanvas canvas, SizeF size, ShimmerPaint paint)
    {
        foreach (var shape in _layout(size.Width))
        {
            var rect = new RectF((float)shape.Rect.X, (float)shape.Rect.Y, (float)shape.Rect.Width, (float)shape.Rect.Height);
            if (shape.IsBar)
            {
                paint.Bar(canvas, rect, shape.Inverted);
                continue;
            }
            Color? fill = shape.FillKey switch
            {
                CdsColorKeys.Layer01 => Layer01,
                CdsColorKeys.LayerAccent01 => LayerAccent01,
                CdsColorKeys.BorderSubtle01 => BorderSubtle01,
                _ => null,
            };
            if (fill is null) continue;
            canvas.FillColor = fill;
            canvas.FillRectangle(rect);
        }
    }
}

/// <summary>
/// A loading placeholder in the shape of a data table: an optional title block, a toolbar with a button skeleton, a header row
/// and <see cref="RowCount"/> body rows of <see cref="ColumnCount"/> pulsing 64 by 16 bars (48 high rows, <c>border-subtle-01</c>
/// dividers; header bars invert the skeleton tokens). Show it in the place the table will appear while the first rows load, and
/// match <see cref="ColumnCount"/>, <see cref="Headers"/> and about <see cref="RowCount"/> to the real table so nothing shifts;
/// keep real titles and headers visible when you know them. When reloading or paging a visible table keep its rows and use an
/// inline loading indicator. The bars stop pulsing under reduced motion. The skeleton is decorative: name it with
/// <see cref="Label"/> ("Clusters (loading)"), mark the region busy and announce completion with the loaded content.
/// </summary>
[ContentProperty(nameof(Headers))]
public class CdsDataTableSkeleton : CdsControl
{
    /// <summary>Bindable property for <see cref="RowCount"/>.</summary>
    public static readonly BindableProperty RowCountProperty = BindableProperty.Create(
        nameof(RowCount), typeof(int), typeof(CdsDataTableSkeleton), 5,
        coerceValue: static (_, v) => Math.Max(0, (int)v), propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="ColumnCount"/>.</summary>
    public static readonly BindableProperty ColumnCountProperty = BindableProperty.Create(
        nameof(ColumnCount), typeof(int), typeof(CdsDataTableSkeleton), 5,
        coerceValue: static (_, v) => Math.Max(1, (int)v), propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="ShowHeader"/>.</summary>
    public static readonly BindableProperty ShowHeaderProperty = BindableProperty.Create(
        nameof(ShowHeader), typeof(bool), typeof(CdsDataTableSkeleton), true, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="ShowToolbar"/>.</summary>
    public static readonly BindableProperty ShowToolbarProperty = BindableProperty.Create(
        nameof(ShowToolbar), typeof(bool), typeof(CdsDataTableSkeleton), true, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="UseZebraStyles"/>.</summary>
    public static readonly BindableProperty UseZebraStylesProperty = BindableProperty.Create(
        nameof(UseZebraStyles), typeof(bool), typeof(CdsDataTableSkeleton), false, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="Label"/>.</summary>
    public static readonly BindableProperty LabelProperty = BindableProperty.Create(
        nameof(Label), typeof(string), typeof(CdsDataTableSkeleton), "Table (loading)", propertyChanged: OnChanged);

    readonly CdsItemCollection<string> _headers = [];
    readonly Grid _root = new();
    // The whole table drawn as one view (a 10 by 8 skeleton built from views had over 260 native views); real header
    // labels sit over it.
    readonly CdsDataTableSkeletonCanvas _canvas = new() { VerticalOptions = LayoutOptions.Start };
    Grid? _labels;

    /// <summary>Creates a 5 by 5 skeleton with a title block and toolbar.</summary>
    public CdsDataTableSkeleton()
    {
        HorizontalOptions = LayoutOptions.Fill;
        VerticalOptions = LayoutOptions.Start;
        _headers.CollectionChanged += (_, _) => Rebuild();
        _root.Add(_canvas);
        SetChrome(_root);
        Rebuild();
    }

    /// <summary>The fills and bars drawn at <paramref name="width"/>, back to front.</summary>
    internal List<DataTableSkeletonModel.Shape> ShapesAt(double width) =>
        DataTableSkeletonModel.Shapes(width, RowCount, Math.Max(ColumnCount, _headers.Count), _headers.Count, ShowHeader, ShowToolbar, UseZebraStyles);

    /// <summary>The real header labels over the drawing, or null without <see cref="Headers"/>.</summary>
    internal Grid? Labels => _labels;

    /// <summary>Body rows. Default 5.</summary>
    public int RowCount
    {
        get => (int)GetValue(RowCountProperty);
        set => SetValue(RowCountProperty, value);
    }

    /// <summary>Columns. Default 5 (the number of <see cref="Headers"/> when more are given).</summary>
    public int ColumnCount
    {
        get => (int)GetValue(ColumnCountProperty);
        set => SetValue(ColumnCountProperty, value);
    }

    /// <summary>Real header labels shown instead of header bars (the content property).</summary>
    public IList<string> Headers => _headers;

    /// <summary>Shows the title and description bars above the table. Default true.</summary>
    public bool ShowHeader
    {
        get => (bool)GetValue(ShowHeaderProperty);
        set => SetValue(ShowHeaderProperty, value);
    }

    /// <summary>Shows the toolbar with a button skeleton. Default true.</summary>
    public bool ShowToolbar
    {
        get => (bool)GetValue(ShowToolbarProperty);
        set => SetValue(ShowToolbarProperty, value);
    }

    /// <summary>Alternates the row fill with <c>layer-accent-01</c>.</summary>
    public bool UseZebraStyles
    {
        get => (bool)GetValue(UseZebraStylesProperty);
        set => SetValue(UseZebraStylesProperty, value);
    }

    /// <summary>The accessible name ("Clusters (loading)"). The bars themselves are invisible to screen readers.</summary>
    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    static void OnChanged(BindableObject b, object? o, object? n) => ((CdsDataTableSkeleton)b).Rebuild();

    void Rebuild()
    {
        var columns = Math.Max(ColumnCount, _headers.Count);
        _canvas.SetLayout(ShapesAt, DataTableSkeletonModel.Height(RowCount, ShowHeader, ShowToolbar),
            columns * (CdsDataTableSkeletonTokens.BarWidth + 2 * CdsSpacing.Spacing05));

        if (_labels is not null) _root.Remove(_labels);
        _labels = null;
        if (_headers.Count > 0)
        {
            _labels = new Grid
            {
                HeightRequest = CdsDataTableSkeletonTokens.RowHeight,
                VerticalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, DataTableSkeletonModel.HeaderRowTop(ShowHeader, ShowToolbar), 0, 0),
                InputTransparent = true,
            };
            for (var c = 0; c < columns; c++) _labels.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            for (var c = 0; c < _headers.Count; c++)
            {
                _labels.Add(new CdsText(_headers[c], CdsTypeStyle.HeadingCompact01)
                {
                    VerticalOptions = LayoutOptions.Center,
                    LineBreakMode = LineBreakMode.TailTruncation,
                    Margin = new Thickness(CdsSpacing.Spacing05, 0, CdsSpacing.Spacing05, 0),
                }, c, 0);
            }
            _root.Add(_labels);
        }
        SemanticProperties.SetDescription(_root, Label);
    }
}
