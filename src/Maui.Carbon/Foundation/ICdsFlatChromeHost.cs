namespace Maui.Carbon;

/// <summary>A control's handler that hosts its flat chrome (see <c>CdsControl.SetChrome</c>) and draws its background.</summary>
internal interface ICdsFlatChromeHost
{
    /// <summary>The control placed its flat chrome at <paramref name="frame"/>, in the control's coordinates.</summary>
    void FlatChromeArranged(Rect frame);

    /// <summary>
    /// A flat layout of the chrome arranged its children, in its own coordinates; it is at <paramref name="origin"/> in the
    /// control's. The children's native views, which the control's view hosts, go where they would be in the layout's view.
    /// </summary>
    void FlatChildrenArranged(Layout layout, Point origin);
}
