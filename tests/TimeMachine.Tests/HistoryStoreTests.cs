using TimeMachine.Core;

namespace TimeMachine.Tests;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly DirectoryInfo _tmp = Directory.CreateTempSubdirectory("tm-store-");
    private readonly string _docs, _hist;
    private readonly HistoryStore _store;
    private DateTime _now = new(2026, 12, 16, 1, 0, 0, DateTimeKind.Utc);

    public HistoryStoreTests()
    {
        _docs = Path.Combine(_tmp.FullName, "Docs");
        _hist = Path.Combine(_tmp.FullName, "History");
        Directory.CreateDirectory(Path.Combine(_docs, "Work"));
        File.WriteAllText(Path.Combine(_docs, "a.txt"), "alpha");
        File.WriteAllText(Path.Combine(_docs, "Work", "b.txt"), "bravo");
        _store = new HistoryStore(_hist);
    }

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(_tmp.FullName, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        _tmp.Delete(true);
    }

    private SaveResult Save() { _now = _now.AddHours(1); return _store.Save([_docs], AppConfig.DefaultSkipNames, _now); }
    private string Docs(params string[] p) => Path.Combine([_docs, .. p]);

    [Fact]
    public void First_save_copies_everything_and_lists_folders()
    {
        var r = Save();
        Assert.NotNull(r.Created);
        Assert.Equal(2, r.CopiedFiles);
        var root = _store.ListFolder(r.Created!.Id, _docs)!;
        Assert.Equal(["Work", "a.txt"], root.OrderBy(e => !e.IsDirectory).ThenBy(e => e.Name).Select(e => e.Name));
        Assert.Equal("bravo", File.ReadAllText(_store.ContentOf(r.Created.Id, Docs("Work", "b.txt"))!));
    }

    [Fact]
    public void Nothing_changed_means_no_new_save()
    {
        Save();
        Assert.Null(Save().Created);
        Assert.Single(_store.List());
    }

    [Fact]
    public void Only_new_content_is_copied_and_identical_files_are_stored_once()
    {
        Save();
        File.WriteAllText(Docs("a.txt"), "alpha v2");
        File.WriteAllText(Docs("copy-of-b.txt"), "bravo");
        var r = Save();
        Assert.Equal(1, r.CopiedFiles); // a.txt v2 only: the copy of b has known content
        Assert.Equal(2, _store.List().Count);
    }

    [Fact]
    public void Deleted_file_can_be_restored_from_an_earlier_save()
    {
        var first = Save().Created!;
        File.Delete(Docs("a.txt"));
        Save();
        Assert.DoesNotContain(_store.ListFolder(_store.List()[^1].Id, _docs)!, e => e.Name == "a.txt");
        var target = Docs("a.txt");
        Assert.Equal(1, _store.Restore(first.Id, target, target));
        Assert.Equal("alpha", File.ReadAllText(target));
        Assert.False(File.GetAttributes(target).HasFlag(FileAttributes.ReadOnly));
    }

    [Fact]
    public void Whole_folder_restores_with_subfolders()
    {
        Directory.CreateDirectory(Docs("Work", "Empty"));
        var first = Save().Created!;
        Directory.Delete(Docs("Work"), true);
        var target = Path.Combine(_tmp.FullName, "Restored");
        Assert.Equal(1, _store.Restore(first.Id, Docs("Work"), target));
        Assert.Equal("bravo", File.ReadAllText(Path.Combine(target, "b.txt")));
        Assert.True(Directory.Exists(Path.Combine(target, "Empty")));
    }

    [Fact]
    public void Old_versions_keep_their_content_and_time()
    {
        var first = Save().Created!;
        var oldTime = File.GetLastWriteTimeUtc(Docs("a.txt"));
        File.WriteAllText(Docs("a.txt"), "changed");
        File.SetLastWriteTimeUtc(Docs("a.txt"), oldTime.AddMinutes(5));
        Save();
        var target = Path.Combine(_tmp.FullName, "old-a.txt");
        _store.Restore(first.Id, Docs("a.txt"), target);
        Assert.Equal("alpha", File.ReadAllText(target));
        Assert.Equal(oldTime, File.GetLastWriteTimeUtc(target));
    }

    [Fact]
    public void Skipped_names_are_not_saved()
    {
        Directory.CreateDirectory(Docs("node_modules"));
        File.WriteAllText(Docs("node_modules", "big.js"), "x");
        File.WriteAllText(Docs("download.crdownload"), "x");
        var r = Save().Created!;
        var names = _store.ListFolder(r.Id, _docs)!.Select(e => e.Name).ToList();
        Assert.DoesNotContain("node_modules", names);
        Assert.DoesNotContain("download.crdownload", names);
    }

    [Fact]
    public void Deleting_saves_frees_content_no_other_save_uses()
    {
        var first = Save().Created!;
        File.WriteAllText(Docs("a.txt"), "a much longer second version");
        Save();
        var before = _store.UsedBytes();
        _store.Delete(first.Id);
        var freed = _store.CollectGarbage();
        Assert.Equal("alpha".Length, freed); // b.txt is still used by the second save
        Assert.Equal(before - freed, _store.UsedBytes());
    }

    [Fact]
    public void Prune_to_size_keeps_the_newest()
    {
        for (var i = 0; i < 5; i++) { File.WriteAllText(Docs("a.txt"), new string('x', 100 * (i + 1))); Save(); }
        _store.Prune(RetentionPolicy.Default, _now, maxBytes: 600);
        Assert.True(_store.UsedBytes() <= 600 || _store.List().Count == 1);
        Assert.Equal(new string('x', 500), File.ReadAllText(_store.ContentOf(_store.List()[^1].Id, Docs("a.txt"))!));
    }

    [Fact]
    public void Paths_outside_protected_folders_are_not_found()
    {
        var r = Save().Created!;
        Assert.Null(_store.ListFolder(r.Id, _tmp.FullName));
        Assert.Null(_store.ListFolder(r.Id, Docs("Nope")));
        Assert.Null(_store.ContentOf(r.Id, Docs("nope.txt")));
        Assert.Throws<FileNotFoundException>(() => _store.Restore(r.Id, Docs("nope.txt"), Docs("x")));
    }

    [Fact]
    public void Saver_does_nothing_without_folders_or_history_path()
    {
        Assert.Null(Saver.Run(new AppConfig(), _now, _ => 0).Created);
        var r = Saver.Run(new AppConfig { Folders = [_docs], HistoryPath = _hist }, _now, _ => 1_000_000);
        Assert.NotNull(r.Created);
    }
}
