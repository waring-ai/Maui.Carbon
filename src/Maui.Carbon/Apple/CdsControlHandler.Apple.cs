using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using PlatformContentView = Microsoft.Maui.Platform.ContentView;

namespace Maui.Carbon;

/// <summary>
/// The handler of every <see cref="CdsControl"/> on iOS and Mac Catalyst: MAUI's content view handler, except for a
/// control whose chrome is flat (<see cref="CdsControl.SetChrome(View)"/>). That chrome layout gets no native view; the
/// control's own view hosts the chrome's children, which the chrome's layout manager still measures and arranges, and
/// draws the chrome's solid background as a plain layer at the chrome's frame, behind the children. A chrome that is a
/// plain <see cref="Border"/> around such a layout is drawn by MAUI's own border layer (<see cref="MauiCALayer"/>, as the
/// border's view would), and the chrome's tooltip is the control view's unless the control has one of its own.
/// <para>
/// Layouts the control built inside its flat chrome that need no view either (<see cref="CdsControl.CanBeFlatNested"/>)
/// get a <see cref="CdsFlatLayoutHandler"/>: no native view, and their children's native views are hosted here too, in
/// the same order (a layout's children where it would be). The view hit-tests as the layouts' views would have: a point
/// outside a layout's frame reaches none of its children, and a layout's empty area takes a touch from what is under it
/// when the layout is enabled and not input-transparent (<see cref="LayoutView.HitTest"/>).
/// </para>
/// </summary>
/// <remarks>
/// A MAUI layout or content view costs about 145 native calls on Mac Catalyst: its creation and property mapping, and
/// MAUI's safe-area check, which walks <c>Superview</c> up to the window each time the view is attached (and makes every
/// view below it walk one level further). A control is a content view, so a chrome layout inside it doubles that for
/// the control. With no handler of its own the chrome is measured and arranged by the control, in the control view's
/// coordinates (see <see cref="CdsControl.SetChrome(View)"/>).
/// </remarks>
internal sealed class CdsControlHandler : ContentViewHandler, ICdsFlatChromeHost
{
    // A background layer moves and recolors at once, as a view's own layer does (a plain layer animates both).
    static readonly NSDictionary<NSString, NSObject> NoAnimations = new(
        [new NSString("position"), new NSString("bounds"), new NSString("backgroundColor"), new NSString("contents")],
        [NSNull.Null, NSNull.Null, NSNull.Null, NSNull.Null]);

    static readonly IPropertyMapper<IContentView, IContentViewHandler> ControlMapper =
        new PropertyMapper<IContentView, IContentViewHandler>(Mapper)
        {
            [nameof(IContentView.Content)] = MapControlContent,
            [nameof(IToolTipElement.ToolTip)] = MapControlToolTip,
        };

    // What the border layer draws (MAUI maps these on a border's view).
    static readonly HashSet<string> BorderProperties =
    [
        VisualElement.BackgroundProperty.PropertyName, VisualElement.BackgroundColorProperty.PropertyName, Border.StrokeProperty.PropertyName,
        Border.StrokeThicknessProperty.PropertyName, Border.StrokeShapeProperty.PropertyName, Border.StrokeDashArrayProperty.PropertyName,
        Border.StrokeDashOffsetProperty.PropertyName, Border.StrokeLineCapProperty.PropertyName, Border.StrokeLineJoinProperty.PropertyName,
        Border.StrokeMiterLimitProperty.PropertyName,
    ];

    // The chrome as set (the layout, or the border around it) and the layout whose children the view hosts.
    View? _root;
    Layout? _flat;
    // The flat layouts nested in it, which this handler made flat, and those that needed their view again.
    readonly HashSet<Layout> _nested = [];
    readonly HashSet<Layout> _keepNative = [];
    UIView[] _hosted = [];
    CALayer? _background;
    Rect _backgroundFrame;

    public CdsControlHandler() : base(ControlMapper)
    {
    }

    /// <summary>The flat chrome whose children this handler's view hosts, if the control has one.</summary>
    internal Layout? FlatChrome => _flat;

    /// <inheritdoc/>
    protected override PlatformContentView CreatePlatformView()
    {
        if (VirtualView is null) throw new InvalidOperationException("VirtualView must be set to create a ContentView");
        return new CdsFlatHostView { CrossPlatformLayout = VirtualView };
    }

    /// <inheritdoc/>
    protected override void DisconnectHandler(PlatformContentView platformView)
    {
        Track(null, null);
        base.DisconnectHandler(platformView);
    }

    /// <inheritdoc/>
    public void FlatChildrenArranged(Layout layout, Point origin)
    {
        // Arranged at their place in the layout: right where the layout is at the control's origin.
        if (origin == Point.Zero || PlatformView is not { } host) return;
        // As PlatformArrange places a view (by its center, mirrored in a right-to-left superview), in the control's view:
        // mirroring at each flat layout's view and then at the control's comes to mirroring once at the control's.
        var mirror = host.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
        var midX = (double)(host.Bounds.Right - host.Bounds.Width / 2);
        foreach (var child in layout)
        {
            if (child is not View view || view.Handler is not IPlatformViewHandler handler || handler is ICdsFlatLayoutHandler) continue;
            if ((handler.ContainerView ?? handler.PlatformView) is not { } native) continue;
            var center = view.Frame.Center.Offset(origin.X, origin.Y);
            native.Center = new CGPoint(mirror ? 2 * midX - center.X : center.X, center.Y);
        }
    }

    /// <summary>A nested flat layout's measure was invalidated: as its view would, invalidate the view that hosts its children.</summary>
    internal void OnFlatLayoutMeasureInvalidated() => VirtualView?.InvalidateMeasure();

    /// <summary>A nested flat layout's z index changed: its children move with it.</summary>
    internal void OnFlatLayoutOrderChanged() => SyncChildren();

    static void MapControlContent(IContentViewHandler handler, IContentView view)
    {
        if (handler is CdsControlHandler control) control.UpdateContent();
        else MapContent(handler, view);
    }

    static void MapControlToolTip(IContentViewHandler handler, IContentView view)
    {
        if (handler is CdsControlHandler control) control.UpdateToolTip();
        else ViewHandler.MapToolTip(handler, view);
    }

    void UpdateContent()
    {
        var control = VirtualView as CdsControl;
        var flat = control?.FlatChrome;
        Track(flat is null ? null : control!.FlatRoot, flat);
        UpdateToolTip();
        if (flat is null)
        {
            MapContent(this, VirtualView);
            return;
        }
        PlatformView.ClearSubviews();
        (flat as ICdsFlatLayout)?.OnHosted();
        SyncChildren();
        UpdateBackground();
    }

    // The control's own tooltip, or else its flat chrome's (which has no view to show it).
    void UpdateToolTip()
    {
        if (PlatformView is not { } platform) return;
        platform.UpdateToolTip((VirtualView as IToolTipElement)?.ToolTip ?? (_root as IToolTipElement)?.ToolTip);
    }

    /// <inheritdoc/>
    public void FlatChromeArranged(Rect frame)
    {
        if (frame == _backgroundFrame) return;
        _backgroundFrame = frame;
        if (_background is null) return;
        _background.Frame = frame.ToCGRect();
        if (_background is MauiCALayer)
        {
            // It draws its shape for its bounds, which it reads when laid out.
            _background.SetNeedsLayout();
            _background.SetNeedsDisplay();
        }
    }

    void OnChromePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not { } name) return;
        if (name == ToolTipProperties.TextProperty.PropertyName) UpdateToolTip();
        else if (name == VisualElement.BackgroundProperty.PropertyName || name == VisualElement.BackgroundColorProperty.PropertyName
            || (_root is Border && BorderProperties.Contains(name)))
            UpdateBackground();
    }

    // The chrome's paint, drawn by a layer that sits behind the children: a border's fill and stroke, as MAUI draws them on
    // a border's view (StrokeExtensions.UpdateMauiCALayer), or a layout's solid background (made the first time it is needed).
    void UpdateBackground()
    {
        if (_root is Border border)
        {
            UpdateBorder(border);
            return;
        }
        if (_flat is not { } chrome || PlatformView is not { } platform) return;
        var color = CdsControl.FlatBackground(chrome);
        if (_background is null)
        {
            if (color is null || color.Alpha == 0) return;
            _background = new CALayer { ZPosition = -1, Actions = NoAnimations, Frame = _backgroundFrame.ToCGRect() };
            platform.Layer.InsertSublayer(_background, 0);
        }
        _background.BackgroundColor = color is null || color.Alpha == 0 ? null : color.ToCGColor();
    }

    void UpdateBorder(Border border)
    {
        if (PlatformView is not { } platform) return;
        if (_background is not MauiCALayer layer)
        {
            layer = new MauiCALayer { ZPosition = -1, Actions = NoAnimations, Frame = _backgroundFrame.ToCGRect() };
            platform.Layer.InsertSublayer(layer, 0);
            _background = layer;
        }
        IBorderStroke stroke = border;
        layer.SetBackground(((IView)border).Background ?? new SolidPaint(Colors.Transparent));
        layer.SetBorderBrush(stroke.Stroke);
        layer.SetBorderWidth(stroke.StrokeThickness);
        layer.SetBorderDash(stroke.StrokeDashPattern, stroke.StrokeDashOffset);
        layer.SetBorderMiterLimit(stroke.StrokeMiterLimit);
        layer.SetBorderLineJoin(stroke.StrokeLineJoin);
        layer.SetBorderLineCap(stroke.StrokeLineCap);
        layer.SetBorderShape(stroke.Shape);
    }

    void Track(View? root, Layout? flat)
    {
        if (ReferenceEquals(flat, _flat) && ReferenceEquals(root, _root)) return;
        // Nested layouts get their views back from their parents' handlers once the chrome has a view of its own.
        foreach (var nested in _nested.ToArray()) Unflatten(nested);
        _keepNative.Clear();
        _hosted = [];
        if (((IElementHandler)this).PlatformView is CdsFlatHostView host) host.HitMap = null;
        if (_flat is not null)
        {
            _flat.ChildAdded -= OnChromeChildrenChanged;
            _flat.ChildRemoved -= OnChromeChildrenChanged;
        }
        if (_root is not null) _root.PropertyChanged -= OnChromePropertyChanged;
        _background?.RemoveFromSuperLayer();
        _background = null;
        _backgroundFrame = default;
        _flat = flat;
        _root = root;
        if (flat is not null)
        {
            flat.ChildAdded += OnChromeChildrenChanged;
            flat.ChildRemoved += OnChromeChildrenChanged;
        }
        if (root is not null) root.PropertyChanged += OnChromePropertyChanged;
    }

    void OnChromeChildrenChanged(object? sender, ElementEventArgs e) => SyncChildren();

    // Makes the view's subviews the native views of the chrome's children, in z order (as MAUI's layout handler does), a
    // nested flat layout's children taking its place; flattens the nested layouts that can be and unflattens those that
    // left the chrome.
    void SyncChildren()
    {
        if (_flat is not { } chrome || MauiContext is not { } context || PlatformView is not CdsFlatHostView platform) return;
        var views = new List<UIView>();
        var elements = new List<IView>();
        var chains = new List<View[]>();
        var blockers = new List<FlatHitMap.Blocker>();
        var seen = new HashSet<Layout>();
        var chain = new List<View>();
        if (_root is Border border) chain.Add(border);
        chain.Add(chrome);
        Collect(chrome);

        // Nested layouts that left the chrome (or now have a parent with a view) get their views back where they go.
        foreach (var nested in _nested.ToArray())
            if (!seen.Contains(nested)) Unflatten(nested);

        var wanted = views.ToArray();
        platform.HitMap = new FlatHitMap(wanted, chains.ToArray(), blockers.ToArray());
        if (wanted.AsSpan().SequenceEqual(_hosted)) return;
        _hosted = wanted;
        // Read after the children's views were made: a layout that became a view again has taken its children's views.
        foreach (var sub in platform.Subviews)
            if (Array.IndexOf(wanted, sub) < 0) sub.RemoveFromSuperview();
        for (var i = 0; i < wanted.Length; i++)
        {
            platform.InsertSubview(wanted[i], i);
            if (elements[i].FlowDirection == FlowDirection.MatchParent) wanted[i].UpdateFlowDirection(elements[i]);
        }
        platform.SetNeedsLayout();
        VirtualView?.InvalidateMeasure();

        void Collect(Layout layout)
        {
            foreach (var child in layout.OrderBy(c => c.ZIndex))
            {
                if (child is Layout nested && Flatten(nested, context))
                {
                    seen.Add(nested);
                    // Its empty area is drawn where its view would be: above what came before it, under its children.
                    blockers.Add(new FlatHitMap.Blocker(nested, chain.ToArray(), views.Count));
                    chain.Add(nested);
                    Collect(nested);
                    chain.RemoveAt(chain.Count - 1);
                    continue;
                }
                views.Add(child.ToPlatform(context));
                elements.Add(child);
                chains.Add(chain.ToArray());
            }
        }
    }

    // Gives a nested layout no view of its own when it can have none; true when it is flat.
    bool Flatten(Layout layout, IMauiContext context)
    {
        if (layout.Handler is CdsFlatLayoutHandler { } existing)
        {
            if (ReferenceEquals(existing.Host, this)) return true;
            // Moved here from another control's chrome before that control looked again.
            existing.Host.Unflatten(layout);
        }
        if (layout.Handler is not null || _keepNative.Contains(layout) || !CdsControl.CanBeFlatNested(layout)) return false;
        var handler = new CdsFlatLayoutHandler(this);
        handler.SetMauiContext(context);
        layout.Handler = handler;
        _nested.Add(layout);
        layout.ChildAdded += OnChromeChildrenChanged;
        layout.ChildRemoved += OnChromeChildrenChanged;
        layout.PropertyChanged += OnNestedPropertyChanged;
        return true;
    }

    // Gives a nested layout (and the flat layouts in it) back to MAUI: its next parent's handler makes its view.
    internal void Unflatten(Layout layout)
    {
        if (!_nested.Remove(layout)) return;
        foreach (var child in layout)
            if (child is Layout nested && _nested.Contains(nested)) Unflatten(nested);
        layout.ChildAdded -= OnChromeChildrenChanged;
        layout.ChildRemoved -= OnChromeChildrenChanged;
        layout.PropertyChanged -= OnNestedPropertyChanged;
        if (layout.Handler is CdsFlatLayoutHandler { } handler && ReferenceEquals(handler.Host, this)) layout.Handler = null;
    }

    // A nested layout given what needs a view of its own keeps its view from then on.
    void OnNestedPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not Layout layout || e.PropertyName is not { } name || !CdsControl.AffectsFlatNested(name)) return;
        if (CdsControl.CanBeFlatNested(layout)) return;
        _keepNative.Add(layout);
        Unflatten(layout);
        SyncChildren();
    }
}

/// <summary>The view of a <see cref="CdsControl"/>: MAUI's content view, hit-tested as the views of its flat layouts would have been.</summary>
internal sealed class CdsFlatHostView : PlatformContentView
{
    /// <summary>The hosted views and the flat layouts around them, when the chrome is flat.</summary>
    internal FlatHitMap? HitMap { get; set; }

    /// <inheritdoc/>
    public override UIView? HitTest(CGPoint point, UIEvent? uievent)
    {
        var hit = base.HitTest(point, uievent);
        return hit is null || HitMap is not { } map || ReferenceEquals(hit, this) ? hit : map.Resolve(this, hit, point, uievent);
    }
}

/// <summary>
/// Hit-tests a control view's hosted views as the views of the flat layouts around them would have: a view is reached only
/// inside every flat layout around it (a view's bounds bound its subviews' hits), and the empty area of a flat layout that
/// is enabled and not input-transparent takes a touch from what is drawn under it (MAUI's <see cref="LayoutView"/>).
/// </summary>
internal sealed class FlatHitMap
{
    /// <summary>A nested flat layout, the flat layouts around it, and the index of the first hosted view drawn above it.</summary>
    internal readonly record struct Blocker(Layout Layout, View[] Chain, int Start);

    readonly UIView[] _views;
    readonly View[][] _chains;
    readonly Blocker[] _blockers;
    readonly Dictionary<IntPtr, int> _index;

    /// <param name="views">The hosted views in z order.</param>
    /// <param name="chains">For each view, the flat views around it, outermost first.</param>
    /// <param name="blockers">The nested flat layouts, in z order.</param>
    internal FlatHitMap(UIView[] views, View[][] chains, Blocker[] blockers)
    {
        _views = views;
        _chains = chains;
        _blockers = blockers;
        _index = new Dictionary<IntPtr, int>(views.Length);
        for (var i = 0; i < views.Length; i++) _index[views[i].Handle] = i;
    }

    /// <summary>What a touch at <paramref name="point"/> hits, given what UIKit found in the host's subviews.</summary>
    internal UIView Resolve(UIView host, UIView hit, CGPoint point, UIEvent? uievent)
    {
        var index = IndexOf(host, hit);
        if (index < 0) return hit;
        var p = new Point(point.X, point.Y);
        if (!Inside(_chains[index], p)) return Search(host, p, point, uievent);
        for (var b = _blockers.Length - 1; b >= 0 && _blockers[b].Start > index; b--)
            if (Takes(_blockers[b], p)) return host;
        return hit;
    }

    // The hosted view the hit view is or is in.
    int IndexOf(UIView host, UIView hit)
    {
        for (var view = hit; ;)
        {
            var parent = view.Superview;
            if (parent is null) return -1;
            if (ReferenceEquals(parent, host)) return _index.TryGetValue(view.Handle, out var i) ? i : -1;
            view = parent;
        }
    }

    // Hit-tests the hosted views from the top, the flat layouts' empty areas in between (UIKit's hit lay outside a
    // layout around it).
    UIView Search(UIView host, Point p, CGPoint point, UIEvent? uievent)
    {
        var b = _blockers.Length - 1;
        for (var i = _views.Length - 1; i >= 0; i--)
        {
            for (; b >= 0 && _blockers[b].Start > i; b--)
                if (Takes(_blockers[b], p)) return host;
            if (!Inside(_chains[i], p)) continue;
            var view = _views[i];
            if (view.HitTest(host.ConvertPointToView(point, view), uievent) is { } found) return found;
        }
        for (; b >= 0; b--)
            if (Takes(_blockers[b], p)) return host;
        return host;
    }

    static bool Takes(in Blocker blocker, Point p) =>
        blocker.Layout.IsEnabled && !blocker.Layout.InputTransparent && Inside(blocker.Chain, p, out var origin)
        && Contains(blocker.Layout.Frame.Offset(origin.X, origin.Y), p);

    static bool Inside(View[] chain, Point p) => Inside(chain, p, out _);

    // Whether the point is inside every view of the chain (each frame in its parent's coordinates, the first in the
    // control's); origin: where the last one is in the control.
    static bool Inside(View[] chain, Point p, out Point origin)
    {
        origin = Point.Zero;
        foreach (var view in chain)
        {
            var frame = view.Frame.Offset(origin.X, origin.Y);
            if (!Contains(frame, p)) return false;
            origin = frame.Location;
        }
        return true;
    }

    static bool Contains(Rect frame, Point p) => p.X >= frame.Left && p.X < frame.Right && p.Y >= frame.Top && p.Y < frame.Bottom;
}
