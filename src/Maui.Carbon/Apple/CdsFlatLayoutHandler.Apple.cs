namespace Maui.Carbon;

/// <summary>
/// The handler of a layout nested in a flat chrome (<see cref="CdsControl.CanBeFlatNested"/>): no native view. It measures
/// the layout as MAUI's layout handler does (<see cref="CdsControl.MeasureLayoutLikeHandler"/>) and arranges its children
/// in its own bounds, as its view would, measuring again for a size other than the one measured for. Frames stay MAUI's (in
/// the parent's coordinates); the host places the children's native views, which the control's view hosts.
/// </summary>
internal sealed class CdsFlatLayoutHandler(CdsControlHandler host) : ICdsFlatLayoutHandler
{
    Layout? _layout;
    Size _measuredFor = new(-1, -1);

    /// <summary>The control handler whose view hosts this layout's children.</summary>
    internal CdsControlHandler Host { get; } = host;

    public IView? VirtualView => _layout;

    IElement? IElementHandler.VirtualView => _layout;

    public IMauiContext? MauiContext { get; private set; }

    public object? PlatformView => null;

    public object? ContainerView => null;

    public bool HasContainer
    {
        get => false;
        set { }
    }

    public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;

    public void SetVirtualView(IElement view)
    {
        _layout = (Layout)view;
        _measuredFor = new Size(-1, -1);
        if (!ReferenceEquals(_layout.Handler, this)) _layout.Handler = this;
    }

    // Nothing to map: the layout draws nothing (CanBeFlatNested), and the host watches what would change that.
    public void UpdateValue(string property)
    {
    }

    public void Invoke(string command, object? args = null)
    {
        switch (command)
        {
            case nameof(IView.InvalidateMeasure):
                // As a layout's view does: measure again when next arranged, and invalidate the views around it (the
                // control's, which hosts its children).
                _measuredFor = new Size(-1, -1);
                Host.OnFlatLayoutMeasureInvalidated();
                break;
            case nameof(IView.ZIndex):
                Host.OnFlatLayoutOrderChanged();
                break;
        }
    }

    public void DisconnectHandler()
    {
        _layout = null;
        MauiContext = null;
    }

    public Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
        _layout is null ? Size.Zero : CdsControl.MeasureLayoutLikeHandler(_layout, widthConstraint, heightConstraint, out _measuredFor);

    public void PlatformArrange(Rect frame)
    {
        if (_layout is not ICrossPlatformLayout layout) return;
        if (frame.Size != _measuredFor)
        {
            _measuredFor = frame.Size;
            layout.CrossPlatformMeasure(frame.Width, frame.Height);
        }
        layout.CrossPlatformArrange(new Rect(Point.Zero, frame.Size));
        Host.FlatChildrenArranged(_layout, CdsControl.OriginInControl(_layout));
    }
}
