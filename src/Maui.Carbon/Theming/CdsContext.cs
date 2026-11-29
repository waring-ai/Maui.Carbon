namespace Maui.Carbon;

/// <summary>A view whose resources carry Carbon context (<see cref="CdsContextKeys"/>) for the views under it.</summary>
internal interface ICdsScope;

/// <summary>A content view whose resources carry Carbon context (theme zones, layers, overlay roots).</summary>
internal sealed class CdsScopeView : ContentView, ICdsScope
{
}

/// <summary>
/// The page template's presenter of the page content, which carries the page's context (breakpoint, viewport width): one
/// view for both, so every view of the page sits one native level less deep than under a scope around the presenter.
/// </summary>
internal sealed class CdsPagePresenter : ContentPresenter, ICdsScope
{
}

/// <summary>Reads resource-carried context (<see cref="CdsContextKeys"/>) by walking up the tree.</summary>
internal static class CdsContext
{
    /// <summary>The nearest value of <paramref name="key"/> set by a Carbon scope at or above <paramref name="element"/>, else the app's.</summary>
    internal static object? Find(Element? element, string key)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e is ICdsScope && e is VisualElement scope && scope.Resources.TryGetValue(key, out var v))
                return v;
        }
        return CdsResources.Current is { } app && app.TryGetValue(key, out var a) ? a : null;
    }
}
