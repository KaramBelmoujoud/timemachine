namespace TimeMachine.Core;

/// <summary>Compares a folder as it was in a snapshot with the same folder now.</summary>
public static class FolderDiff
{
    /// <summary>Two times closer than this count as the same (FAT/exFAT store times in 2-second steps).</summary>
    public static readonly TimeSpan TimeTolerance = TimeSpan.FromSeconds(2);

    /// <param name="then">The folder in the snapshot (null when the folder itself did not exist then).</param>
    /// <param name="now">The folder now (null when it has since been deleted).</param>
    /// <returns>Folders first, then files, each by name; deleted items are included so they can be restored.</returns>
    public static IReadOnlyList<DiffEntry> Compare(IEnumerable<FolderEntry>? then, IEnumerable<FolderEntry>? now)
    {
        var thenMap = ToMap(then);
        var nowMap = ToMap(now);
        var result = new List<DiffEntry>(thenMap.Count + nowMap.Count);

        foreach (var (key, t) in thenMap)
        {
            if (!nowMap.TryGetValue(key, out var n) || n.IsDirectory != t.IsDirectory)
            {
                result.Add(new DiffEntry(t.Name, t.IsDirectory, ChangeKind.DeletedSince, t, null));
                continue;
            }
            var changed = !t.IsDirectory && (t.Size != n.Size || (t.LastWriteUtc - n.LastWriteUtc).Duration() > TimeTolerance);
            result.Add(new DiffEntry(t.Name, t.IsDirectory, changed ? ChangeKind.Changed : ChangeKind.Unchanged, t, n));
        }
        foreach (var (key, n) in nowMap)
        {
            if (thenMap.TryGetValue(key, out var t) && t.IsDirectory == n.IsDirectory) continue;
            result.Add(new DiffEntry(n.Name, n.IsDirectory, ChangeKind.AddedSince, null, n));
        }

        result.Sort(static (a, b) =>
        {
            if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
            var c = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            return c != 0 ? c : a.Change.CompareTo(b.Change);
        });
        return result;
    }

    /// <summary>Counts for the summary line ("3 deleted, 5 changed since then").</summary>
    public static (int Deleted, int Changed, int Added) Count(IEnumerable<DiffEntry> diff)
    {
        int d = 0, c = 0, a = 0;
        foreach (var e in diff)
        {
            switch (e.Change)
            {
                case ChangeKind.DeletedSince: d++; break;
                case ChangeKind.Changed: c++; break;
                case ChangeKind.AddedSince: a++; break;
            }
        }
        return (d, c, a);
    }

    private static Dictionary<string, FolderEntry> ToMap(IEnumerable<FolderEntry>? items)
    {
        var map = new Dictionary<string, FolderEntry>(StringComparer.OrdinalIgnoreCase);
        if (items is null) return map;
        foreach (var i in items) map[i.Name] = i; // NTFS is case-insensitive here; last one wins on a (rare) case-sensitive folder
        return map;
    }
}
