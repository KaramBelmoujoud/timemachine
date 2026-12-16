namespace TimeMachine.Core;

/// <summary>How many snapshots to keep, Time Machine style: everything recent, then thinner further back.</summary>
public sealed record RetentionPolicy(TimeSpan KeepAllFor, TimeSpan KeepDailyFor, int MaxSnapshotsPerVolume)
{
    /// <summary>Hourly for 24 hours, one a day for 14 days, one a week after that (about 2 months in all with the cap). Windows allows at most 64 shadow copies per volume; we stay under it so System Restore keeps room.</summary>
    public static RetentionPolicy Default { get; } = new(TimeSpan.FromHours(24), TimeSpan.FromDays(14), 48);
}

public static class Retention
{
    /// <summary>
    /// The owned snapshots to delete. Snapshots Time Machine did not take are never returned,
    /// but they do count towards <see cref="RetentionPolicy.MaxSnapshotsPerVolume"/>.
    /// </summary>
    public static IReadOnlyList<Snapshot> ToDelete(IEnumerable<Snapshot> snapshots, DateTime nowUtc, RetentionPolicy policy)
    {
        var delete = new List<Snapshot>();
        foreach (var volume in snapshots.GroupBy(s => s.Volume, StringComparer.OrdinalIgnoreCase))
        {
            var keep = new List<Snapshot>();
            var seenDays = new HashSet<DateOnly>();
            var seenWeeks = new HashSet<(int, int)>();

            // Newest first, so the newest snapshot of each day or week is the one kept.
            foreach (var s in volume.OrderByDescending(s => s.CreatedUtc))
            {
                if (!s.Owned) { keep.Add(s); continue; }
                var age = nowUtc - s.CreatedUtc;
                bool kept;
                if (age <= policy.KeepAllFor) kept = true;
                else if (age <= policy.KeepDailyFor) kept = seenDays.Add(DateOnly.FromDateTime(s.CreatedUtc));
                else kept = seenWeeks.Add(WeekOf(s.CreatedUtc));
                if (kept) keep.Add(s); else delete.Add(s);
            }

            // Over the cap: drop the oldest owned ones.
            var over = keep.Count - policy.MaxSnapshotsPerVolume;
            if (over > 0)
            {
                foreach (var s in keep.Where(s => s.Owned).OrderBy(s => s.CreatedUtc).Take(over))
                    delete.Add(s);
            }
        }
        return delete;
    }

    private static (int, int) WeekOf(DateTime utc) => (System.Globalization.ISOWeek.GetYear(utc), System.Globalization.ISOWeek.GetWeekOfYear(utc));
}
