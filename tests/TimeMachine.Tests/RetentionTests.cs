using TimeMachine.Core;

namespace TimeMachine.Tests;

public class RetentionTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
    private static Snapshot S(DateTime at) => new(Snapshot.IdFor(at), at);

    [Fact]
    public void Keeps_everything_from_the_last_day()
        => Assert.Empty(Retention.ToDelete(Enumerable.Range(0, 24).Select(h => S(Now.AddHours(-h))), Now, RetentionPolicy.Default));

    [Fact]
    public void Keeps_newest_per_day_after_a_day()
    {
        var day = Now.AddDays(-3).Date;
        var early = S(day.AddHours(8)); var late = S(day.AddHours(20));
        Assert.Equal([early], Retention.ToDelete([early, late], Now, RetentionPolicy.Default));
    }

    [Fact]
    public void Keeps_newest_per_week_after_the_daily_window()
    {
        var mon = new DateTime(2026, 10, 5, 10, 0, 0, DateTimeKind.Utc);
        var delete = Retention.ToDelete([S(mon), S(mon.AddDays(2))], Now, RetentionPolicy.Default);
        Assert.Equal(mon, Assert.Single(delete).CreatedUtc);
    }

    [Fact]
    public void Ids_round_trip_and_sort_by_time()
    {
        var s = S(new DateTime(2026, 12, 16, 1, 30, 5, DateTimeKind.Utc));
        Assert.Equal("20261216T013005Z", s.Id);
        Assert.Equal(s, Snapshot.FromId(s.Id));
        Assert.Null(Snapshot.FromId("nonsense"));
    }

    [Fact]
    public void Guard_and_free_up_pick_oldest_and_keep_the_last()
    {
        var a = S(Now.AddDays(-5)); var b = S(Now.AddHours(-30)); var c = S(Now.AddHours(-1));
        Assert.Equal(a, DiskGuard.NextToDelete([c, a, b]));
        Assert.Null(DiskGuard.NextToDelete([c]));
        Assert.Equal([a, b], DiskGuard.ToFreeUp([a, b, c], Now.AddHours(-24)));
        Assert.Equal([a, b, c], DiskGuard.ToFreeUp([c, b, a], null));
        Assert.True(DiskGuard.IsLow(5, 100));
        Assert.False(DiskGuard.IsLow(10, 100));
    }
}
