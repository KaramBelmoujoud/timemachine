using TimeMachine.Core;

namespace TimeMachine.Tests;

public class TimelineTextTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0);

    [Fact] public void Today() => Assert.Equal("Today, 09:30", TimelineText.Label(Now.Date.AddHours(9.5), Now));
    [Fact] public void Yesterday() => Assert.Equal("Yesterday, 18:00", TimelineText.Label(Now.Date.AddDays(-1).AddHours(18), Now));
    [Fact] public void This_year() => Assert.Equal("Mon 7 Dec, 08:00", TimelineText.Label(new DateTime(2026, 12, 7, 8, 0, 0), Now));
    [Fact] public void Other_year() => Assert.Equal("8 Dec 2025", TimelineText.Label(new DateTime(2025, 12, 8, 8, 0, 0), Now));

    [Fact] public void Summary_none() => Assert.Equal("Nothing has changed here since then.", TimelineText.Summary(0, 0, 0));
    [Fact] public void Summary_only_added() => Assert.Equal("Nothing has been deleted or changed here since then (1 new item added).", TimelineText.Summary(0, 0, 1));
    [Fact] public void Summary_deleted_and_changed() => Assert.Equal("3 items deleted and 1 changed since then.", TimelineText.Summary(3, 1, 4));
    [Fact] public void Summary_one_deleted() => Assert.Equal("1 item deleted since then.", TimelineText.Summary(1, 0, 0));
    [Fact] public void Summary_changed_only() => Assert.Equal("2 items changed since then.", TimelineText.Summary(0, 2, 0));

    [Fact] public void When_today() => Assert.Equal("today at 00:46", TimelineText.When(Now.Date.AddMinutes(46), Now));
    [Fact] public void When_yesterday() => Assert.Equal("yesterday at 18:00", TimelineText.When(Now.Date.AddDays(-1).AddHours(18), Now));
    [Fact] public void When_this_year() => Assert.Equal("on Monday 7 December at 08:00", TimelineText.When(new DateTime(2026, 12, 7, 8, 0, 0), Now));
    [Fact] public void When_other_year() => Assert.Equal("on 8 December 2025 at 08:00", TimelineText.When(new DateTime(2025, 12, 8, 8, 0, 0), Now));

    [Fact] public void Day_today() => Assert.Equal("Today", TimelineText.Day(Now.Date.AddHours(1), Now));
    [Fact] public void Day_yesterday() => Assert.Equal("Yesterday", TimelineText.Day(Now.Date.AddHours(-1), Now));
    [Fact] public void Day_this_year() => Assert.Equal("Monday 7 December", TimelineText.Day(new DateTime(2026, 12, 7, 8, 0, 0), Now));

    [Theory]
    [InlineData(5, "5 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(50L * 1024 * 1024, "50 MB")]
    public void Sizes(long b, string s) => Assert.Equal(s, TimelineText.Size(b));
}
