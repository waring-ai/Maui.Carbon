using System.Globalization;
using System.Text;

namespace Maui.Carbon.Samples.Diagnostics;

internal static partial class DriveMode
{
    sealed partial class Driver
    {
        // The platform's own hit test (UIWindow.HitTest, as a click or hover runs it) at every step points of the window,
        // each point named by the element it reaches: its path of types and child indexes from the window's page. Layouts
        // with no gestures are left off the end, so a touch that a layout's empty area takes and one its control's view
        // takes name the same element: what responds to it is the same. Comparing two builds' maps shows any change in
        // what a click reaches.
        string HitMap(string spec)
        {
#if IOS || MACCATALYST
            var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var name = parts.Length > 0 ? parts[0] : "hitmap";
            var step = parts.Length > 1 ? Number(parts[1]) : 8;
            if (window.Handler?.PlatformView is not UIKit.UIWindow native) throw new DriveException("the window has no native view");
            if (window.Page is not { } page) throw new DriveException("no page");

            var owners = new Dictionary<IntPtr, Element>();
            void Index(Element e)
            {
                if (e is IElement { Handler: IPlatformViewHandler handler })
                {
                    if (handler.PlatformView is { } view) owners[view.Handle] = e;
                    if (handler.ContainerView is { } container) owners[container.Handle] = e;
                }
                foreach (var child in ((IVisualTreeElement)e).GetVisualChildren().OfType<Element>()) Index(child);
            }
            Index(page);

            var paths = new Dictionary<Element, string>();
            string PathOf(Element e)
            {
                if (paths.TryGetValue(e, out var known)) return known;
                var parent = e.Parent;
                var index = parent is IVisualTreeElement tree ? tree.GetVisualChildren().ToList().IndexOf((IVisualTreeElement)e) : 0;
                var path = (parent is null || e == page ? "" : PathOf(parent) + "/") + e.GetType().Name + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
                paths[e] = path;
                return path;
            }
            static bool Inert(Element e) => e is Layout { GestureRecognizers.Count: 0 };

            var ids = new Dictionary<string, int>();
            var rows = new StringBuilder();
            var bounds = native.Bounds;
            for (var y = step / 2.0; y < bounds.Height; y += step)
            {
                for (var x = step / 2.0; x < bounds.Width; x += step)
                {
                    var key = "-";
                    for (var hit = native.HitTest(new CoreGraphics.CGPoint(x, y), null); hit is not null; hit = hit.Superview)
                    {
                        if (!owners.TryGetValue(hit.Handle, out var element)) continue;
                        while (Inert(element) && element.Parent is { } up && element != page) element = up;
                        key = PathOf(element);
                        break;
                    }
                    if (!ids.TryGetValue(key, out var id)) ids[key] = id = ids.Count;
                    rows.Append(id.ToString(CultureInfo.InvariantCulture)).Append(' ');
                }
                rows.Append('\n');
            }
            var text = new StringBuilder();
            text.Append("step ").Append(step).Append('\n');
            foreach (var (key, id) in ids) text.Append('#').Append(id).Append(' ').Append(key).Append('\n');
            text.Append(rows);
            var path = Path.Combine(_shots, name + ".txt");
            File.WriteAllText(path, text.ToString());
            return $"ok {path} ({ids.Count} targets)";
#else
            throw new DriveException("hitmap runs on iOS and Mac Catalyst");
#endif
        }
    }
}
