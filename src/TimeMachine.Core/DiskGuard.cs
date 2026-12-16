namespace TimeMachine.Core;

/// <summary>Keeps history from filling a drive: below the threshold, the oldest saves Time Machine took are deleted first.</summary>
public static class DiskGuard
{
    /// <summary>Free space below this share of the drive counts as low.</summary>
    public const double LowFreeShare = 0.10;

    public static bool IsLow(long freeBytes, long totalBytes) => totalBytes > 0 && (double)freeBytes / totalBytes < LowFreeShare;

    /// <summary>The next save to delete when space is low: the oldest one Time Machine took, never the newest one. Null when none can go.</summary>
    public static Snapshot? NextToDelete(IEnumerable<Snapshot> volumeSnapshots)
    {
        var owned = volumeSnapshots.Where(s => s.Owned).OrderBy(s => s.CreatedUtc).ToList();
        return owned.Count > 1 ? owned[0] : null;
    }

    /// <summary>For "Free up space": the saves Time Machine took on a volume before <paramref name="keepAfterUtc"/> (all of them when null).</summary>
    public static IReadOnlyList<Snapshot> ToFreeUp(IEnumerable<Snapshot> snapshots, string volume, DateTime? keepAfterUtc)
        => snapshots.Where(s => s.Owned && string.Equals(s.Volume, volume, StringComparison.OrdinalIgnoreCase)
                                && (keepAfterUtc is null || s.CreatedUtc < keepAfterUtc))
                    .OrderBy(s => s.CreatedUtc).ToList();
}
