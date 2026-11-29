namespace Maui.Carbon;

/// <summary>A control's handler that hosts its flat chrome (see <c>CdsControl.SetChrome</c>) and draws its background.</summary>
internal interface ICdsFlatChromeHost
{
    /// <summary>The control placed its flat chrome at <paramref name="frame"/>, in the control's coordinates.</summary>
    void FlatChromeArranged(Rect frame);
}
