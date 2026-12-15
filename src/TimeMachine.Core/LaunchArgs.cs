namespace TimeMachine.Core;

/// <summary>
/// What the app was asked to open. The Explorer right-click menu starts it with
/// "--browse &lt;folder&gt;" or "--browse &lt;folder&gt; --select &lt;name&gt;" (for a right-clicked file).
/// </summary>
public sealed record LaunchArgs(string? Folder, string? Select)
{
    public const string BrowseArg = "--browse";
    public const string SelectArg = "--select";

    /// <summary>Arguments that open <paramref name="path"/>: a folder opens as is, a file opens its folder with the file selected.</summary>
    public static string[] For(string path, bool isFolder)
    {
        if (isFolder) return [BrowseArg, path];
        var dir = Path.GetDirectoryName(path);
        var name = Path.GetFileName(path);
        return string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name) ? [BrowseArg, path] : [BrowseArg, dir, SelectArg, name];
    }

    public static LaunchArgs Parse(IReadOnlyList<string> args)
    {
        string? folder = null, select = null;
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(BrowseArg, StringComparison.OrdinalIgnoreCase)) folder = Clean(args[++i]);
            else if (args[i].Equals(SelectArg, StringComparison.OrdinalIgnoreCase)) select = Clean(args[++i]);
        }
        // A file name only: never a path, so --select cannot point outside the folder.
        if (select is not null && (select.Contains('\\') || select.Contains('/') || select is "." or "..")) select = null;
        return new LaunchArgs(folder, folder is null ? null : select);
    }

    private static string? Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Trim('"');
}
