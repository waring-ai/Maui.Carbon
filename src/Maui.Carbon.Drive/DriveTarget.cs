using System.Globalization;
using System.Text.RegularExpressions;

namespace Maui.Carbon.Drive;

/// <summary>
/// A view to act on, as commands write it: <c>@Type</c> (the type or a base type), <c>#AutomationId</c> and/or text, then
/// an optional <c>[n]</c> for the nth match (1 when left out).
/// </summary>
internal sealed partial record DriveTarget(string? Type, string? Id, string? Text, int Index)
{
    [GeneratedRegex(@"\[(\d+)\]\s*$")]
    private static partial Regex IndexSuffix();

    public static DriveTarget Parse(string spec)
    {
        var s = spec.Trim();
        var index = 1;
        if (IndexSuffix().Match(s) is { Success: true } m)
        {
            index = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            s = s[..m.Index].Trim();
        }
        if (index < 1) throw new DriveException("[n] counts from 1");
        string? type = null, id = null;
        while (s.Length > 1 && s[0] is '@' or '#')
        {
            var end = s.IndexOf(' ', StringComparison.Ordinal);
            var token = end < 0 ? s : s[..end];
            s = end < 0 ? "" : s[(end + 1)..].Trim();
            if (token[0] == '@') type = token[1..];
            else id = token[1..];
        }
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1];
        var target = new DriveTarget(type, id, s.Length > 0 ? s : null, index);
        return target.Type is null && target.Id is null && target.Text is null ? throw new DriveException("no target given") : target;
    }

    public override string ToString() =>
        string.Join(' ', new[] { Type is null ? null : "@" + Type, Id is null ? null : "#" + Id, Text is null ? null : '"' + Text + '"' }
            .Where(s => s is not null)) + (Index > 1 ? $" [{Index}]" : "");
}
