namespace Maui.Carbon;

/// <summary>
/// Marks a Carbon layout that can be a control's flat chrome (see <c>CdsControl.SetChrome</c>): it is measured and arranged
/// entirely by its layout manager (no measure or arrange override) and needs no handler of its own, apart from what
/// <see cref="OnHosted"/> stands in for. MAUI's own layouts qualify without it.
/// </summary>
internal interface ICdsFlatLayout
{
    /// <summary>
    /// The control's view is about to make native views for this layout's children: what a layout does when its own
    /// handler is set (it has none as a flat chrome, and is never loaded either: use a child's <c>Loaded</c>).
    /// </summary>
    void OnHosted()
    {
    }
}
