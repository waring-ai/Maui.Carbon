using CoreAnimation;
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
    CALayer? _background;
    Rect _backgroundFrame;

    public CdsControlHandler() : base(ControlMapper)
    {
    }

    /// <summary>The flat chrome whose children this handler's view hosts, if the control has one.</summary>
    internal Layout? FlatChrome => _flat;

    /// <inheritdoc/>
    protected override void DisconnectHandler(PlatformContentView platformView)
    {
        Track(null, null);
        base.DisconnectHandler(platformView);
    }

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

    // Makes the view's subviews the chrome's children's native views, in z order (as MAUI's layout handler does).
    void SyncChildren()
    {
        if (_flat is not { } chrome || MauiContext is not { } context || PlatformView is not { } platform) return;
        var children = chrome.OrderBy(c => c.ZIndex).ToArray();
        var wanted = new UIView[children.Length];
        for (var i = 0; i < children.Length; i++) wanted[i] = children[i].ToPlatform(context);
        var current = platform.Subviews;
        if (current.SequenceEqual(wanted)) return;
        foreach (var sub in current)
            if (Array.IndexOf(wanted, sub) < 0) sub.RemoveFromSuperview();
        for (var i = 0; i < wanted.Length; i++)
        {
            platform.InsertSubview(wanted[i], i);
            if (children[i].FlowDirection == FlowDirection.MatchParent) wanted[i].UpdateFlowDirection(children[i]);
        }
        platform.SetNeedsLayout();
        VirtualView?.InvalidateMeasure();
    }
}

