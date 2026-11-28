using Maui.Carbon.Samples.Diagnostics;

namespace Maui.Carbon.Gallery.Infrastructure;

/// <summary>
/// The gallery's walk mode (tools/profile-gallery.sh): every page in sidebar order, through Shell. The walk itself, its
/// options and its report are <see cref="PageWalk"/>'s; <c>--category</c> takes a <see cref="GalleryCategory"/> name.
/// </summary>
public static class WalkRunner
{
    public static void AttachIfRequested(Window window) =>
        PageWalk.AttachIfRequested(window, new WalkApp("Gallery", Stops, "Pages Shell has cached load faster on a second pass."));

    static IReadOnlyList<WalkStop> Stops() =>
        GalleryRegistry.Entries.Select(e => new WalkStop(
            e.Info.Category.ToString(), e.Info.Title, e.Info.Route,
            () => Shell.Current.GoToAsync("//" + e.Info.Route),
            // GoToAsync can return before Shell has created the page.
            () => Shell.Current.CurrentPage is { } page && page.GetType() == e.PageType ? page : null)
        {
            Note = () => Shell.Current.CurrentState.Location.OriginalString.EndsWith("/" + e.Info.Route, StringComparison.Ordinal) ? "already open" : null,
        }).ToList();
}
