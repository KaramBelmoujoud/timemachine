using TimeMachine.Core;

namespace TimeMachine.Tests;

public class TimelineTextTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0);

    [Fact] public void Today() => Assert.Equal("Today, 09:30", TimelineText.Label(Now.Date.AddHours(9.5), Now));
    [Fact] public void Yesterday() => Assert.Equal("Yesterday, 18:00", TimelineText.Label(Now.Date.AddDays(-1).AddHours(18), Now));
    [Fact] public void This_year() => Assert.Equal("Mon 7 Dec, 08:00", TimelineText.Label(new DateTime(2026, 12, 7, 8, 0, 0), Now));
    [Fact] public void Other_year() => Assert.Equal("8 Dec 2025", TimelineText.Label(new DateTime(2025, 12, 8, 8, 0, 0), Now));

    [Fact] public void Summary_none() => Assert.Equal("No changes since then", TimelineText.Summary(0, 0, 0));
    [Fact] public void Summary_some() => Assert.Equal("3 deleted, 1 new since then", TimelineText.Summary(3, 0, 1));

    [Theory]
    [InlineData(5, "5 bytes")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(50L * 1024 * 1024, "50 MB")]
    public void Sizes(long b, string s) => Assert.Equal(s, TimelineText.Size(b));
}
