namespace Maui.Carbon.Gallery.Infrastructure;

/// <summary>
/// The gallery's sidebar: Carbon's side nav, with one collapsible group per category holding that category's pages. A group's
/// rows are built the first time it opens (most are never opened in a session). The current page's group opens itself, and
/// closes again when navigation moves to another category: every open row is laid out again when the current row changes
/// (its label turns semibold), so leaving all visited groups open slowed each navigation as the walk went on.
/// Rows navigate to the page's Shell route, so the walk and snapshot runners, which navigate by route, are unaffected.
/// </summary>
public sealed class GallerySideNav : CdsSideNav
{
    readonly Dictionary<GalleryCategory, CdsSideNavMenu> _menus = [];
    readonly Dictionary<string, CdsSideNavMenuItem> _rows = [];
    CdsSideNavMenuItem? _active;
    string? _route;
    GalleryCategory? _category;
    Size? _measuredFor;

    public GallerySideNav()
    {
        MeasureInvalidated += (_, _) => _measuredFor = null;
        IsFixed = true;
        Label = "Gallery";
        Header = new GalleryFlyoutHeader();
        var items = new CdsSideNavItems();
        foreach (var group in GalleryRegistry.Entries.GroupBy(e => e.Info.Category))
        {
            var menu = new CdsSideNavMenu { Text = AppShell.Spaced(group.Key) };
            var entries = group.ToList();
            menu.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CdsSideNavMenu.IsExpanded) && menu.IsExpanded) Fill(menu, entries);
            };
            _menus[group.Key] = menu;
            items.Add(menu);
        }
        Body = items;
    }

    // Shell (Mac Catalyst, iOS) arranges flyout content without measuring it first, so the nav would be placed with its
    // unmeasured size: 0 wide. It only ever lives in the flyout, so it measures itself here, when its size or content changed.
    protected override Size ArrangeOverride(Rect bounds)
    {
        if (_measuredFor != bounds.Size)
        {
            ((IView)this).Measure(bounds.Width, bounds.Height);
            _measuredFor = bounds.Size;
        }
        return base.ArrangeOverride(bounds);
    }

    /// <summary>Marks the page at <paramref name="route"/> as current and opens its group.</summary>
    public void Show(string route)
    {
        if (route == _route) return;
        _route = route;
        if (_active is not null) _active.IsActive = false;
        _active = null;
        if (GalleryRegistry.Entries.FirstOrDefault(e => e.Info.Route == route) is not { } entry) return;
        var category = entry.Info.Category;
        if (_category is { } previous && previous != category) _menus[previous].IsExpanded = false;
        _category = category;
        _menus[category].IsExpanded = true;
        if (_rows.TryGetValue(route, out var row))
        {
            row.IsActive = true;
            _active = row;
        }
    }

    void Fill(CdsSideNavMenu menu, List<GalleryEntry> entries)
    {
        if (menu.Items.Count > 0) return;
        foreach (var entry in entries)
        {
            var route = entry.Info.Route;
            var row = new CdsSideNavMenuItem(entry.Info.Title, route == _route);
            row.Clicked += async (_, _) => await Shell.Current.GoToAsync("//" + route);
            if (row.IsActive) _active = row;
            _rows[route] = row;
            menu.Items.Add(row);
        }
    }
}
