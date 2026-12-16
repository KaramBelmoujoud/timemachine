using TimeMachine.Core;

namespace TimeMachine.Tests;

public class SpaceTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 1, 0, 0, DateTimeKind.Utc);
    private static Snapshot S(int hoursAgo, bool owned = true, string vol = @"C:\") => new(Guid.NewGuid().ToString("B"), vol, "dev", Now.AddHours(-hoursAgo), owned);

    [Theory]
    [InlineData(@"C:\Games\", @"C:\Games")]
    [InlineData(@"d:/SteamLibrary", @"D:\SteamLibrary")]
    [InlineData(@"C:\", null)]
    [InlineData(@"C:", null)]
    [InlineData(@"C:\a\..\b", null)]
    [InlineData(@"C:\a\*", null)]
    [InlineData(@"\\server\share", null)]
    [InlineData("", null)]
    public void Folders_are_normalized_or_refused(string input, string? expected) => Assert.Equal(expected, Exclusions.Normalize(input));

    [Fact]
    public void Registry_lines_cover_everything_below_each_folder_once()
        => Assert.Equal([@"C:\Games\* /s", @"D:\Steam\* /s"], Exclusions.ToRegistryLines([@"C:\Games", @"c:\games\", @"D:\Steam", @"C:\"]));

    [Fact]
    public void Defaults_include_game_libraries_on_each_protected_drive()
    {
        var d = Exclusions.Defaults([@"C:\", @"D:\"]);
        Assert.Contains(@"C:\Program Files (x86)", d);
        Assert.Contains(@"D:\SteamLibrary", d);
        Assert.Contains(@"D:\XboxGames", d);
        Assert.All(d, f => Assert.NotNull(Exclusions.Normalize(f)));
    }

    [Fact]
    public void Config_combines_defaults_and_user_folders()
    {
        var on = new ServiceConfig { ProtectedVolumes = [@"C:\"], ExcludedFolders = [@"C:\Big"] };
        Assert.Contains(@"C:\Big", on.AllExclusions);
        Assert.Contains(@"C:\Program Files", on.AllExclusions);
        var off = on with { UseDefaultExclusions = false };
        Assert.Equal([@"C:\Big"], off.AllExclusions);
    }

    [Theory]
    [InlineData(5, 100, true)]
    [InlineData(10, 100, false)]
    [InlineData(50, 100, false)]
    [InlineData(0, 0, false)]
    public void Low_space(long free, long total, bool low) => Assert.Equal(low, DiskGuard.IsLow(free, total));

    [Fact]
    public void Guard_deletes_oldest_owned_but_never_the_newest_or_foreign()
    {
        var foreign = S(100, owned: false); var old = S(50); var newer = S(1);
        Assert.Equal(old, DiskGuard.NextToDelete([foreign, newer, old]));
        Assert.Null(DiskGuard.NextToDelete([foreign, newer]));
    }

    [Fact]
    public void Free_up_keeps_recent_and_foreign_and_other_drives()
    {
        var foreign = S(100, owned: false); var old = S(30); var recent = S(2); var otherDrive = S(30, vol: @"D:\");
        var all = new[] { foreign, old, recent, otherDrive };
        Assert.Equal([old], DiskGuard.ToFreeUp(all, @"C:\", Now.AddHours(-24)));
        Assert.Equal([old, recent], DiskGuard.ToFreeUp(all, @"c:\", null));
    }

    [Fact]
    public void Status_with_storage_round_trips()
    {
        var st = new ServiceStatus([@"C:\"], TimeSpan.FromHours(1), null, null, null) { Storage = [new(@"C:\", 3_000, 9_000)], ExcludedFolders = [@"C:\Big"] };
        var back = Protocol.ReadResponse(Protocol.Write(new Response(true, Status: st)))!.Status!;
        Assert.Equal(3_000, back.Storage[0].UsedBytes);
        Assert.Equal([@"C:\Big"], back.ExcludedFolders);
    }
}
