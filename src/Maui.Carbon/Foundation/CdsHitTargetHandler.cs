using Microsoft.Maui.Handlers;

namespace Maui.Carbon;

/// <summary>Handler for <see cref="CdsHitTarget"/>: a native button with every bit of native chrome removed.</summary>
public partial class CdsHitTargetHandler : ButtonHandler
{
    /// <summary>
    /// The property mapper. It builds on the view mapper, not the button's: a hit target has no text, image, padding, stroke
    /// or corners, and the button's mappers for them (and the ones MAUI's controls add) would run for every hit target as
    /// its handler connects, a measurable share of building a table's rows.
    /// </summary>
    public static readonly IPropertyMapper<CdsHitTarget, CdsHitTargetHandler> HitTargetMapper =
        new PropertyMapper<CdsHitTarget, CdsHitTargetHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IView.Background)] = MapChrome,
            [nameof(CdsHitTarget.Role)] = MapAccessibility,
            [nameof(CdsHitTarget.IsChecked)] = MapAccessibility,
            [nameof(CdsHitTarget.IsSelected)] = MapAccessibility,
            [nameof(CdsHitTarget.IsExpanded)] = MapAccessibility,
            [nameof(CdsHitTarget.IsReadOnly)] = MapAccessibility,
            [nameof(CdsHitTarget.CurrentKind)] = MapAccessibility,
            [nameof(CdsHitTarget.AccessibleValue)] = MapAccessibility,
            [nameof(IView.IsEnabled)] = MapIsEnabled,
            [nameof(CdsHitTarget.IsTabStop)] = static (h, t) => h.UpdateTabStop(t),
        };

    /// <summary>Creates the handler.</summary>
    public CdsHitTargetHandler() : base(HitTargetMapper, CommandMapper)
    {
    }

    static void MapChrome(CdsHitTargetHandler handler, CdsHitTarget target) => handler.StripChrome();

    static void MapAccessibility(CdsHitTargetHandler handler, CdsHitTarget target) => handler.UpdateAccessibility(target);

    static void MapIsEnabled(CdsHitTargetHandler handler, CdsHitTarget target)
    {
        ViewHandler.MapIsEnabled(handler, target);
        handler.UpdateAccessibility(target);
    }

    partial void StripChrome();

    partial void UpdateAccessibility(CdsHitTarget target);

    partial void UpdateTabStop(CdsHitTarget target);
}
