using TimeMachine.Core;

namespace TimeMachine.Tests;

public class RestorePlannerTests
{
    private static readonly DateTime When = new(2026, 12, 14, 9, 0, 0);

    [Fact]
    public void Uses_the_original_path_when_free()
        => Assert.Equal(Path.Combine("dir", "a.txt"), RestorePlanner.ChooseTarget(Path.Combine("dir", "a.txt"), When, _ => false));

    [Fact]
    public void Adds_a_restored_suffix_when_taken()
    {
        var taken = new HashSet<string> { Path.Combine("dir", "a.txt") };
        Assert.Equal(Path.Combine("dir", "a (restored 14 Dec 2026 09.00).txt"), RestorePlanner.ChooseTarget(Path.Combine("dir", "a.txt"), When, taken.Contains));
    }

    [Fact]
    public void Counts_up_when_the_suffix_is_taken_too()
    {
        var taken = new HashSet<string> { Path.Combine("dir", "a.txt"), Path.Combine("dir", "a (restored 14 Dec 2026 09.00).txt") };
        Assert.Equal(Path.Combine("dir", "a (restored 14 Dec 2026 09.00 2).txt"), RestorePlanner.ChooseTarget(Path.Combine("dir", "a.txt"), When, taken.Contains));
    }
}
