namespace TimeMachine.Core;

/// <summary>Keeps history from filling a drive.</summary>
public static class DiskGuard
{
    /// <summary>Free space below this share of the drive counts as low.</summary>
    public const double LowFreeShare = 0.10;

    public static bool IsLow(long freeBytes, long totalBytes) => totalBytes > 0 && (double)freeBytes / totalBytes < LowFreeShare;

    /// <summary>The save to delete next when space runs out: the oldest, never the only one left.</summary>
    public static Snapshot? NextToDelete(IEnumerable<Snapshot> snapshots)
    {
        var all = snapshots.OrderBy(s => s.CreatedUtc).ToList();
        return all.Count > 1 ? all[0] : null;
    }

    /// <summary>For "Free up space": the saves taken before <paramref name="keepAfterUtc"/>, or all of them when null.</summary>
    public static IReadOnlyList<Snapshot> ToFreeUp(IEnumerable<Snapshot> snapshots, DateTime? keepAfterUtc)
        => snapshots.Where(s => keepAfterUtc is null || s.CreatedUtc < keepAfterUtc).OrderBy(s => s.CreatedUtc).ToList();
}
