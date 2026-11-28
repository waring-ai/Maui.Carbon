using System.Globalization;
using System.Text;
#if IOS || MACCATALYST
using Microsoft.Maui.Platform;
using UIKit;
#endif

namespace Maui.Carbon.Samples.Diagnostics;

/// <summary>
/// The native view tree's depth under a stop, as MAUI's safe-area code pays for it on iOS and Mac Catalyst: once a
/// <c>MauiView</c> (the native view of every layout and content view) is attached to a window, its first layout walks
/// <c>Superview</c> up to the window, one native call and one managed type check per ancestor. That walk dominates the
/// native calls a page makes, so its cost is the sum of every <c>MauiView</c>'s depth.
/// </summary>
/// <remarks>
/// Each ancestor on a walk is charged one hop, to its owner: the Carbon control or app view that built it ("CdsTable &gt;
/// Grid" for a grid inside a table's template, "app IssuesView" for the app's own view), or its native class for a view
/// with no element (UIKit's window containers, MAUI's <c>WrapperView</c>). An owner's hops are the walks its native views
/// lengthen: removing one level from a control saves one hop for every <c>MauiView</c> under each of its instances.
/// </remarks>
internal static class NativeDepth
{
    internal sealed record Census(int MauiViews, long Hops, int MaxDepth, IReadOnlyDictionary<string, long> HopsByOwner,
        IReadOnlyDictionary<string, int> ViewsByOwner)
    {
        public static readonly Census Empty = new(0, 0, 0, new Dictionary<string, long>(), new Dictionary<string, int>());
    }

    public static Census Of(Element root)
    {
#if IOS || MACCATALYST
        if (root is not IElement { Handler.PlatformView: UIView top }) return Census.Empty;
        var elements = new Dictionary<UIView, Element>();
        void Map(Element e)
        {
            if (e is IElement { Handler: { } handler })
            {
                if (handler.PlatformView is UIView platform) elements.TryAdd(platform, e);
                if (handler is IViewHandler { ContainerView: UIView container }) elements.TryAdd(container, e);
            }
            foreach (var child in ((IVisualTreeElement)e).GetVisualChildren()) if (child is Element c) Map(c);
        }
        for (var e = root; e is not null; e = e.Parent) Map(e is Window ? root : e);
        Map(root);
        string Label(UIView v) => elements.TryGetValue(v, out var e) ? Owner(e) : v.Class.Name ?? v.GetType().Name;
        var chain = new List<string>();
        for (var v = top.Superview; v is not null; v = v.Superview) chain.Add(Label(v));
        chain.Reverse();
        var hops = new Dictionary<string, long>(StringComparer.Ordinal);
        var views = new Dictionary<string, int>(StringComparer.Ordinal);
        var count = 0;
        long total = 0;
        var max = 0;
        void Visit(UIView v)
        {
            if (v is MauiView)
            {
                count++;
                total += chain.Count;
                max = Math.Max(max, chain.Count);
                foreach (var owner in chain) hops[owner] = hops.GetValueOrDefault(owner) + 1;
            }
            var label = Label(v);
            if (v is MauiView) views[label] = views.GetValueOrDefault(label) + 1;
            chain.Add(label);
            foreach (var child in v.Subviews) Visit(child);
            chain.RemoveAt(chain.Count - 1);
        }
        Visit(top);
        return new Census(count, total, max, hops, views);
#else
        return Census.Empty;
#endif
    }

#if IOS || MACCATALYST
    // The element's nearest ancestor-or-self that Carbon or the app defined (not MAUI's own controls).
    static string Owner(Element e)
    {
        var maui = typeof(Element).Assembly;
        var owner = e;
        while (owner is not null && owner.GetType().Assembly == maui) owner = owner.Parent;
        if (owner is null) return "maui " + e.GetType().Name;
        var prefix = owner.GetType().Assembly == typeof(CdsControl).Assembly ? "" : "app ";
        return owner == e ? prefix + e.GetType().Name : $"{prefix}{owner.GetType().Name} > {e.GetType().Name}";
    }
#endif

    public static string ToCsv(IReadOnlyList<(string Stop, Census Census)> stops)
    {
        var sb = new StringBuilder("kind,name,maui_views,hops,max_depth\n");
        var viewOwners = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, c) in stops)
            foreach (var (owner, n) in c.ViewsByOwner) viewOwners[owner] = viewOwners.GetValueOrDefault(owner) + n;
        foreach (var (stop, c) in stops)
            sb.Append(CultureInfo.InvariantCulture, $"stop,\"{stop}\",{c.MauiViews},{c.Hops},{c.MaxDepth}\n");
        var owners = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (_, c) in stops)
            foreach (var (owner, n) in c.HopsByOwner) owners[owner] = owners.GetValueOrDefault(owner) + n;
        foreach (var (owner, n) in owners.OrderByDescending(o => o.Value))
            sb.Append(CultureInfo.InvariantCulture, $"owner,\"{owner}\",{viewOwners.GetValueOrDefault(owner)},{n},\n");
        foreach (var (owner, n) in viewOwners.Where(v => !owners.ContainsKey(v.Key)).OrderByDescending(v => v.Value))
            sb.Append(CultureInfo.InvariantCulture, $"owner,\"{owner}\",{n},0,\n");
        return sb.ToString();
    }
}
