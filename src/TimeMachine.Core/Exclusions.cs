namespace TimeMachine.Core;

/// <summary>
/// Folders whose files are left out of new saves, so deleting them (a game, an app) frees the space right away.
/// Applied through Windows' own setting for this, HKLM\SYSTEM\CurrentControlSet\Control\BackupRestore\FilesNotToSnapshot:
/// Windows removes matching files from each new shadow copy just after it is taken. Microsoft calls it best effort.
/// </summary>
public static class Exclusions
{
    public const string RegistryKey = @"SYSTEM\CurrentControlSet\Control\BackupRestore\FilesNotToSnapshot";
    public const string RegistryValueName = "TimeMachine";

    /// <summary>Game libraries and installed apps: big, re-downloadable, and the usual reason to delete something to free space.</summary>
    public static IReadOnlyList<string> Defaults(IEnumerable<string> volumes)
    {
        var list = new List<string>
        {
            @"C:\Program Files",
            @"C:\Program Files (x86)",
            @"C:\ProgramData\Microsoft\Windows\WER",
            @"C:\Windows\SoftwareDistribution\Download",
        };
        foreach (var v in volumes.Select(SnapshotPaths.VolumeOf).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            list.Add(v + "SteamLibrary");
            list.Add(v + "XboxGames");
            list.Add(v + "Epic Games");
            list.Add(v + "Games");
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A user folder is accepted only as a plain absolute folder on a local drive (no wildcards, no "..").</summary>
    public static string? Normalize(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var f = folder.Trim().Replace('/', '\\').TrimEnd('\\');
        var vol = SnapshotPaths.VolumeOf(f.Length == 2 ? f + "\\" : f);
        if (vol is null) return null;
        var rel = SnapshotPaths.RelativeToVolume(vol, f);
        if (rel is null || rel.Length == 0) return null; // a whole drive can't be skipped: turn history off instead
        return vol + rel;
    }

    /// <summary>The REG_MULTI_SZ lines: every file under each folder, recursively ("C:\Games\* /s").</summary>
    public static string[] ToRegistryLines(IEnumerable<string> folders)
        => folders.Select(Normalize).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Select(f => f + @"\* /s").ToArray();
}
