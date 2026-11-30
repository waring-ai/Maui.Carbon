namespace Maui.Carbon.Drive;

/// <summary>
/// What drive mode needs from an app: its pages, how to open one, and any commands of its own. Only
/// <see cref="Pages"/> and <see cref="OpenAsync"/> must be written; the rest have defaults.
/// </summary>
public interface IDriveApp
{
    /// <summary>The page commands act on; null (the default) uses the window's page.</summary>
    Page? CurrentPage => null;

    /// <summary>
    /// Views outside <see cref="CurrentPage"/> that targets also match, searched after the page (a Shell flyout, say).
    /// None by default.
    /// </summary>
    IEnumerable<Element> ExtraRoots => [];

    /// <summary>The app's lines for the <c>help</c> command, shown after the built-in commands. Empty by default.</summary>
    string Help => "";

    /// <summary>
    /// The pages the <c>open</c> command takes, one per line, those containing <paramref name="filter"/> when it is not
    /// empty. Answers the <c>pages</c> command.
    /// </summary>
    string Pages(string filter);

    /// <summary>
    /// Opens the page named <paramref name="name"/> (the text after <c>open</c>) and says which, such as
    /// <c>"ok settings"</c>. Throws <see cref="DriveException"/> when there is no such page.
    /// </summary>
    Task<string> OpenAsync(string name);

    /// <summary>
    /// Runs one of the app's own commands (sign in, open a panel, seed data) and returns what it did, or returns null when
    /// <paramref name="verb"/> is not one of them. Runs before the built-in commands, so it can replace one.
    /// Throws <see cref="DriveException"/> when the command cannot run. Returns null by default.
    /// </summary>
    /// <param name="verb">The first word of the command line, lower case.</param>
    /// <param name="rest">The rest of the line, trimmed.</param>
    Task<string?> TryExecuteAsync(string verb, string rest) => Task.FromResult<string?>(null);
}
