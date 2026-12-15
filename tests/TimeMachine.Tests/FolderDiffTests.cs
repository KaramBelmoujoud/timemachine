using TimeMachine.Core;

namespace TimeMachine.Tests;

public class FolderDiffTests
{
    private static readonly DateTime T = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
    private static FolderEntry F(string n, long size = 10, int secs = 0) => new(n, false, size, T.AddSeconds(secs));
    private static FolderEntry D(string n) => new(n, true, 0, T);

    [Fact]
    public void Finds_deleted_changed_added_and_unchanged()
    {
        var then = new[] { F("gone.txt"), F("edited.docx", 10), F("same.png"), D("Photos") };
        var now = new[] { F("edited.docx", 99), F("same.png"), D("Photos"), F("new.pdf") };
        var diff = FolderDiff.Compare(then, now);

        Assert.Equal(ChangeKind.DeletedSince, diff.Single(e => e.Name == "gone.txt").Change);
        Assert.Equal(ChangeKind.Changed, diff.Single(e => e.Name == "edited.docx").Change);
        Assert.Equal(ChangeKind.Unchanged, diff.Single(e => e.Name == "same.png").Change);
        Assert.Equal(ChangeKind.Unchanged, diff.Single(e => e.Name == "Photos").Change);
        Assert.Equal(ChangeKind.AddedSince, diff.Single(e => e.Name == "new.pdf").Change);
        Assert.Equal((1, 1, 1), FolderDiff.Count(diff));
    }

    [Fact]
    public void Folders_come_first_then_names()
    {
        var diff = FolderDiff.Compare([F("b.txt"), D("Zed"), F("A.txt"), D("alpha")], []);
        Assert.Equal(["alpha", "Zed", "A.txt", "b.txt"], diff.Select(d => d.Name));
    }

    [Fact]
    public void Small_time_differences_are_not_changes()
    {
        var diff = FolderDiff.Compare([F("a", 10, 0)], [F("a", 10, 1)]);
        Assert.Equal(ChangeKind.Unchanged, diff[0].Change);
        diff = FolderDiff.Compare([F("a", 10, 0)], [F("a", 10, 5)]);
        Assert.Equal(ChangeKind.Changed, diff[0].Change);
    }

    [Fact]
    public void Names_match_without_case()
    {
        var diff = FolderDiff.Compare([F("Report.DOCX")], [F("report.docx")]);
        Assert.Single(diff);
        Assert.Equal(ChangeKind.Unchanged, diff[0].Change);
    }

    [Fact]
    public void File_replaced_by_folder_counts_as_deleted_and_added()
    {
        var diff = FolderDiff.Compare([F("x")], [D("x")]);
        Assert.Equal(2, diff.Count);
        Assert.Contains(diff, d => d.Change == ChangeKind.DeletedSince && !d.IsDirectory);
        Assert.Contains(diff, d => d.Change == ChangeKind.AddedSince && d.IsDirectory);
    }

    [Fact]
    public void Folder_deleted_since_then_shows_everything_as_deleted()
    {
        var diff = FolderDiff.Compare([F("a"), F("b")], null);
        Assert.All(diff, d => Assert.Equal(ChangeKind.DeletedSince, d.Change));
    }

    [Fact]
    public void Folder_that_did_not_exist_then_shows_everything_as_added()
    {
        var diff = FolderDiff.Compare(null, [F("a")]);
        Assert.Equal(ChangeKind.AddedSince, Assert.Single(diff).Change);
    }
}
