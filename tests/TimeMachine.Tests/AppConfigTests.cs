using TimeMachine.Core;

namespace TimeMachine.Tests;

public class AppConfigTests
{
    [Fact]
    public void Adding_a_parent_replaces_folders_inside_it()
    {
        var c = new AppConfig().WithFolder(@"C:\Users\me\Docs\Work").WithFolder(@"D:\Photos").WithFolder(@"C:\Users\me\Docs\");
        Assert.Equal([@"D:\Photos", @"C:\Users\me\Docs"], c.Folders);
        Assert.Equal([@"D:\Photos"], c.WithoutFolder(@"c:\users\me\docs").Folders);
    }

    [Theory]
    [InlineData(@"C:\", "Pick a folder, not a whole drive.")]
    [InlineData(@"\\server\share", "Pick a folder on this PC.")]
    [InlineData(@"D:\History\sub", "That folder holds the history itself, so it can't be protected.")]
    [InlineData(@"D:\", "Pick a folder, not a whole drive.")]
    [InlineData(@"C:\Users\me\Docs\x", "That folder is already protected (it's inside a protected folder).")]
    [InlineData(@"C:\Users\me\Pictures", null)]
    public void New_folder_checks(string folder, string? error)
    {
        var c = new AppConfig { HistoryPath = @"D:\History", Folders = [@"C:\Users\me\Docs"] };
        Assert.Equal(error, c.CheckNewFolder(folder));
    }

    [Fact]
    public void Protecting_the_folder_that_contains_history_is_refused()
        => Assert.NotNull(new AppConfig { HistoryPath = @"D:\Stuff\TimeMachine History" }.CheckNewFolder(@"D:\Stuff"));

    [Theory]
    [InlineData("node_modules", true)]
    [InlineData("NODE_MODULES", true)]
    [InlineData("report.tmp", true)]
    [InlineData("~$report.docx", true)]
    [InlineData("report.docx", false)]
    [InlineData("partial.txt", false)]
    public void Skip_names(string name, bool skip) => Assert.Equal(skip, AppConfig.Matches(name, AppConfig.DefaultSkipNames));

    [Fact]
    public void History_goes_on_the_roomiest_non_system_drive()
    {
        Assert.Equal(Path.Combine(@"E:\", "TimeMachine History"),
            AppConfig.SuggestHistoryPath([(@"C:\", 900, true), (@"D:\", 100, false), (@"E:\", 500, false)], @"C:\Users\me"));
        Assert.Equal(Path.Combine(@"C:\Users\me", "TimeMachine History"), AppConfig.SuggestHistoryPath([(@"C:\", 900, true)], @"C:\Users\me"));
    }

    [Fact]
    public void Limit_defaults_to_a_tenth_of_the_history_drive()
    {
        Assert.Equal(100, Saver.Limit(new AppConfig { HistoryPath = @"D:\H" }, _ => 1000));
        Assert.Equal(42, Saver.Limit(new AppConfig { HistoryPath = @"D:\H", MaxBytes = 42 }, _ => 1000));
    }

    [Fact]
    public void Config_round_trips_and_survives_corruption()
    {
        var dir = Directory.CreateTempSubdirectory("tm-test-");
        try
        {
            var path = Path.Combine(dir.FullName, "config.json");
            new AppConfig { Folders = [@"C:\A"], HistoryPath = @"D:\H", IntervalMinutes = 30 }.Save(path);
            var back = AppConfig.Load(path);
            Assert.Equal([@"C:\A"], back.Folders);
            Assert.Equal(TimeSpan.FromMinutes(30), back.Interval);
            File.WriteAllText(path, "{ broken");
            Assert.Empty(AppConfig.Load(path).Folders);
        }
        finally { dir.Delete(true); }
    }
}
