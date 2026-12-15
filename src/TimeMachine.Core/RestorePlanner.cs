namespace TimeMachine.Core;

/// <summary>Decides where a restored file goes, never overwriting what is there now.</summary>
public static class RestorePlanner
{
    /// <summary>
    /// The path to restore to. When <paramref name="targetPath"/> is free it is used as is; otherwise
    /// "report (restored 14 Dec 2026 09.00).docx", then "... 2)", "... 3)" and so on.
    /// </summary>
    public static string ChooseTarget(string targetPath, DateTime snapshotLocal, Func<string, bool> exists)
    {
        if (!exists(targetPath)) return targetPath;
        var dir = Path.GetDirectoryName(targetPath) ?? "";
        var isFolder = targetPath.EndsWith('\\') || targetPath.EndsWith('/');
        var trimmed = targetPath.TrimEnd('\\', '/');
        var name = isFolder ? Path.GetFileName(trimmed) : Path.GetFileNameWithoutExtension(trimmed);
        var ext = isFolder ? "" : Path.GetExtension(trimmed);
        if (isFolder) dir = Path.GetDirectoryName(trimmed) ?? "";
        var stamp = snapshotLocal.ToString("d MMM yyyy HH.mm", System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 1; i < 10_000; i++)
        {
            var suffix = i == 1 ? $" (restored {stamp})" : $" (restored {stamp} {i})";
            var candidate = Path.Combine(dir, name + suffix + ext);
            if (!exists(candidate)) return candidate;
        }
        throw new IOException("Could not find a free name to restore to.");
    }
}
