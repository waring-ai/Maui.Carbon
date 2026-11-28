using Maui.Carbon.Samples.Diagnostics;

namespace Maui.Carbon.Gallery.Infrastructure;

/// <summary>
/// The gallery's drive mode (tools/gallery-drive.sh): <see cref="DriveMode"/> runs the commands; this opens gallery pages
/// through Shell and lets targets match the side nav too.
/// </summary>
public static class DriveRunner
{
    public static void AttachIfRequested(Window window) => DriveMode.AttachIfRequested(window, new GalleryDrive());

    sealed class GalleryDrive : IDriveApp
    {
        public Page? CurrentPage => Shell.Current?.CurrentPage;

        public IEnumerable<Element> ExtraRoots => Shell.Current?.FlyoutContent is Element flyout ? [flyout] : [];

        public string Help => "";

        public string Pages(string filter) =>
            string.Join('\n', GalleryRegistry.Entries
                .Where(e => filter.Length == 0 || e.Info.Route.Contains(filter, StringComparison.OrdinalIgnoreCase) || e.Info.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .Select(e => $"{e.Info.Route}  ({e.Info.Title})"));

        public async Task<string> OpenAsync(string name)
        {
            var key = name.Replace(" ", "", StringComparison.Ordinal);
            var entries = GalleryRegistry.Entries;
            var entry = entries.FirstOrDefault(e => string.Equals(e.Info.Route, key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Info.Title.Replace(" ", "", StringComparison.Ordinal), key, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                var near = entries.Where(e => e.Info.Route.Contains(key, StringComparison.OrdinalIgnoreCase)).ToList();
                if (near.Count != 1)
                    throw new DriveException(near.Count == 0 ? $"no page '{name}' (pages lists them)" : $"'{name}' matches {string.Join(", ", near.Select(e => e.Info.Route))}");
                entry = near[0];
            }
            await Shell.Current.GoToAsync("//" + entry.Info.Route);
            return $"ok {entry.Info.Route} ({entry.Info.Title})";
        }

        public Task<string?> TryExecuteAsync(string verb, string rest) => Task.FromResult<string?>(null);
    }
}
