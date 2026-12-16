using TimeMachine.Core;

namespace TimeMachine.Tests;

public class RetentionTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    private static int _n;
    private static Snapshot S(DateTime at, bool owned = true, string vol = @"C:\") => new($"{{{++_n}}}", vol, "dev", at, owned);

    [Fact]
    public void Keeps_everything_from_the_last_day()
    {
        var snaps = Enumerable.Range(0, 24).Select(h => S(Now.AddHours(-h))).ToList();
        Assert.Empty(Retention.ToDelete(snaps, Now, RetentionPolicy.Default));
    }

    [Fact]
    public void Keeps_one_per_day_after_a_day_newest_of_each()
    {
        var day = Now.AddDays(-3).Date;
        var early = S(day.AddHours(8)); var late = S(day.AddHours(20));
        var delete = Retention.ToDelete([early, late], Now, RetentionPolicy.Default);
        Assert.Equal([early], delete);
    }

    [Fact]
    public void Keeps_one_per_week_after_the_daily_window()
    {
        // Mon and Wed of the same ISO week, both older than 30 days.
        var mon = new DateTime(2026, 10, 5, 10, 0, 0, DateTimeKind.Utc);
        var wed = mon.AddDays(2);
        var delete = Retention.ToDelete([S(mon), S(wed)], Now, RetentionPolicy.Default);
        Assert.Equal(mon, Assert.Single(delete).CreatedUtc);
    }

    [Fact]
    public void Never_deletes_snapshots_it_did_not_take()
    {
        var day = Now.AddDays(-3).Date;
        var snaps = new[] { S(day.AddHours(8), owned: false), S(day.AddHours(9), owned: false), S(day.AddHours(20), owned: false) };
        Assert.Empty(Retention.ToDelete(snaps, Now, RetentionPolicy.Default));
    }

    [Fact]
    public void Cap_drops_oldest_owned_and_counts_foreign_ones()
    {
        var policy = RetentionPolicy.Default with { MaxSnapshotsPerVolume = 3 };
        var foreign = S(Now.AddHours(-10), owned: false);
        var a = S(Now.AddHours(-5)); var b = S(Now.AddHours(-4)); var c = S(Now.AddHours(-3));
        var delete = Retention.ToDelete([foreign, a, b, c], Now, policy);
        Assert.Equal([a], delete);
    }

    [Fact]
    public void Volumes_are_handled_separately()
    {
        var policy = RetentionPolicy.Default with { MaxSnapshotsPerVolume = 1 };
        var c = S(Now.AddHours(-1), vol: @"C:\"); var d = S(Now.AddHours(-1), vol: @"D:\");
        Assert.Empty(Retention.ToDelete([c, d], Now, policy));
    }

    [Fact]
    public void Default_policy_reaches_back_about_two_months_with_hourly_saves()
    {
        // A snapshot every hour for 120 days, pruned as the service does each hour.
        var start = Now.AddDays(-120);
        var kept = new List<Snapshot>();
        for (var t = start; t <= Now; t = t.AddHours(1))
        {
            kept.Add(S(t));
            var drop = Retention.ToDelete(kept, t, RetentionPolicy.Default).ToHashSet();
            kept.RemoveAll(drop.Contains);
        }
        Assert.True(kept.Count <= 48);
        var oldest = Now - kept.Min(s => s.CreatedUtc);
        Assert.True(oldest > TimeSpan.FromDays(60), $"only reaches back {oldest.TotalDays:0} days");
    }
}
