namespace TimeMachine.Core;

/// <summary>Which saves to keep, Time Machine style: everything recent, thinner further back.</summary>
public sealed record RetentionPolicy(TimeSpan KeepAllFor, TimeSpan KeepDailyFor)
{
    /// <summary>Every save for 24 hours, one a day for 30 days, one a week after that. The size limit decides how far back that goes.</summary>
    public static RetentionPolicy Default { get; } = new(TimeSpan.FromHours(24), TimeSpan.FromDays(30));
}

public static class Retention
{
    /// <summary>The saves the policy thins out. The newest of each day (then week) is the one kept.</summary>
    public static IReadOnlyList<Snapshot> ToDelete(IEnumerable<Snapshot> snapshots, DateTime nowUtc, RetentionPolicy policy)
    {
        var delete = new List<Snapshot>();
        var seenDays = new HashSet<DateOnly>();
        var seenWeeks = new HashSet<(int, int)>();
        foreach (var s in snapshots.OrderByDescending(s => s.CreatedUtc))
        {
            var age = nowUtc - s.CreatedUtc;
            bool keep;
            if (age <= policy.KeepAllFor) keep = true;
            else if (age <= policy.KeepDailyFor) keep = seenDays.Add(DateOnly.FromDateTime(s.CreatedUtc));
            else keep = seenWeeks.Add((System.Globalization.ISOWeek.GetYear(s.CreatedUtc), System.Globalization.ISOWeek.GetWeekOfYear(s.CreatedUtc)));
            if (!keep) delete.Add(s);
        }
        return delete;
    }
}
