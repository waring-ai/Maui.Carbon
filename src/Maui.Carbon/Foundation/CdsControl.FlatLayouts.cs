using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Maui.Carbon;

// Layouts nested in a flat chrome. On iOS and Mac Catalyst a layout the control built itself, inside its flat chrome, that
// needs nothing of a native view either gets a handler with no native view (CdsFlatLayoutHandler): MAUI measures and
// arranges it as any layout, through that handler, and the control's view hosts its children's native views, as it hosts
// the chrome's. Only the control's own layouts are flattened: app content keeps the views and handlers it expects.
public abstract partial class CdsControl
{
    // The layouts controls built: the layouts in a control's first chrome. Layouts added later (by the control or the
    // app) keep their native views.
    static readonly ConditionalWeakTable<Layout, object> OwnLayouts = new();
    bool _ownLayoutsMarked;

    static void MarkOwnLayouts(View view)
    {
        switch (view)
        {
            case CdsControl:
                // A control in the chrome marks its own.
                return;
            case Layout layout:
                OwnLayouts.AddOrUpdate(layout, layout);
                foreach (var child in layout)
                    if (child is View childView) MarkOwnLayouts(childView);
                return;
            case Border { Content: { } content }:
                MarkOwnLayouts(content);
                return;
        }
    }

    /// <summary>Whether a layout nested in a flat chrome can be flat as well: one the control built, of MAUI's or marked
    /// as needing no handler of its own, that paints nothing and needs no view for anything else.</summary>
    /// <remarks>
    /// Input transparency and enabled state are allowed: the children get the effective values themselves, and the
    /// control's view hit-tests the layout's empty area as its view would (see CdsControlHandler). A layout clips, paints,
    /// hides, transforms, takes gestures or carries semantics only through a native view; nor would it raise
    /// <see cref="VisualElement.Loaded"/>.
    /// </remarks>
    internal static bool CanBeFlatNested(Layout layout) =>
        OwnLayouts.TryGetValue(layout, out _) && IsFlatLayout(layout)
        && Brush.IsNullOrEmpty(layout.Background) && layout.BackgroundColor is null
        && layout.Opacity == 1 && layout.Clip is null && layout.Shadow is null && layout.GestureRecognizers.Count == 0
        && layout.IsVisible && !layout.IsClippedToBounds
        && layout.TranslationX == 0 && layout.TranslationY == 0 && layout.Scale == 1 && layout.ScaleX == 1 && layout.ScaleY == 1
        && layout.Rotation == 0 && layout.RotationX == 0 && layout.RotationY == 0
        && layout.AutomationId is null && SemanticProperties.GetDescription(layout) is null && SemanticProperties.GetHint(layout) is null
        && SemanticProperties.GetHeadingLevel(layout) == SemanticHeadingLevel.None
        && AutomationProperties.GetIsInAccessibleTree(layout) is null && AutomationProperties.GetExcludedWithChildren(layout) is null
        && ToolTipProperties.GetText(layout) is null && FlyoutBase.GetContextFlyout(layout) is null
        && CdsSemantics.GetGroupName(layout) is null && CdsSemantics.GetGroupHint(layout) is null
        && !HasLoadedHandlers(layout);

    /// <summary>
    /// Where a view of a flat chrome is in its control's coordinates: its frame and its ancestors' up to the control added
    /// up (frames stay MAUI's, each in its parent's coordinates).
    /// </summary>
    internal static Point OriginInControl(View view)
    {
        var origin = Point.Zero;
        for (Element? e = view; e is View v and not CdsControl; e = e.Parent)
            origin = origin.Offset(v.Frame.X, v.Frame.Y);
        return origin;
    }

    /// <summary>The properties after which a flat nested layout is checked again (<see cref="CanBeFlatNested"/>).</summary>
    internal static bool AffectsFlatNested(string property) => NativeOnlyProperties.Contains(property);

    // MAUI raises Loaded and Unloaded from the view's native view: a layout with handlers for them keeps its view.
    [DynamicDependency("_loaded", typeof(VisualElement))]
    [DynamicDependency("_unloaded", typeof(VisualElement))]
    static bool HasLoadedHandlers(VisualElement view) =>
        LoadedField?.GetValue(view) is not null || UnloadedField?.GetValue(view) is not null;

    internal static readonly FieldInfo? LoadedField = typeof(VisualElement).GetField("_loaded", BindingFlags.Instance | BindingFlags.NonPublic);
    internal static readonly FieldInfo? UnloadedField = typeof(VisualElement).GetField("_unloaded", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>
    /// Measures a layout as its handler would on iOS (GetDesiredSizeFromHandler: its explicit and maximum size bound the
    /// constraints, its layout manager measures, then its explicit, maximum and minimum sizes apply), margin excluded.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="widthConstraint">The width available, margin excluded.</param>
    /// <param name="heightConstraint">The height available, margin excluded.</param>
    /// <param name="measuredFor">The size the layout manager measured at (a layout's view measures again when arranged at another).</param>
    internal static Size MeasureLayoutLikeHandler(Layout layout, double widthConstraint, double heightConstraint, out Size measuredFor)
    {
        IView view = layout;
        widthConstraint = IsSet(view.Width) ? view.Width : Math.Min(widthConstraint, view.MaximumWidth);
        heightConstraint = IsSet(view.Height) ? view.Height : Math.Min(heightConstraint, view.MaximumHeight);
        measuredFor = new Size(widthConstraint, heightConstraint);
        var size = ((ICrossPlatformLayout)layout).CrossPlatformMeasure(widthConstraint, heightConstraint);
        return new Size(ResolveLength(size.Width, view.Width, view.MinimumWidth, view.MaximumWidth),
            ResolveLength(size.Height, view.Height, view.MinimumHeight, view.MaximumHeight));
    }

    // As MAUI resolves a measured length: comparisons, since an unset minimum is NaN.
    static double ResolveLength(double measured, double explicitLength, double min, double max)
    {
        var length = IsSet(explicitLength) ? explicitLength : measured;
        if (max < length) length = max;
        if (min > length) length = min;
        return length;
    }
}
