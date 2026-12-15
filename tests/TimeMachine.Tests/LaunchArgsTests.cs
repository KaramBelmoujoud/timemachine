using TimeMachine.Core;

namespace TimeMachine.Tests;

public class LaunchArgsTests
{
    [Fact]
    public void Folder_round_trips() => Assert.Equal(new LaunchArgs("dir", null), LaunchArgs.Parse(LaunchArgs.For("dir", isFolder: true)));

    [Fact]
    public void File_opens_its_folder_and_selects_it()
    {
        var path = Path.Combine("dir", "report.docx");
        Assert.Equal(new LaunchArgs("dir", "report.docx"), LaunchArgs.Parse(LaunchArgs.For(path, isFolder: false)));
    }

    [Fact]
    public void Nothing_given() => Assert.Equal(new LaunchArgs(null, null), LaunchArgs.Parse([]));

    [Fact]
    public void Flags_ignore_case_and_quotes() => Assert.Equal(new LaunchArgs(@"C:\x", "a.txt"), LaunchArgs.Parse(["--BROWSE", "\"C:\\x\"", "--select", "a.txt"]));

    [Theory]
    [InlineData(@"..\secret.txt")]
    [InlineData("sub/a.txt")]
    [InlineData("..")]
    public void Select_must_be_a_plain_name(string sel) => Assert.Null(LaunchArgs.Parse(["--browse", "dir", "--select", sel]).Select);

    [Fact]
    public void Select_without_folder_is_ignored() => Assert.Null(LaunchArgs.Parse(["--select", "a.txt"]).Select);
}
