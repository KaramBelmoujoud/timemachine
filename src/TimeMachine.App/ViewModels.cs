using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using TimeMachine.Core;

namespace TimeMachine.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
    protected void Raise(params string[] names)
    {
        foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}

/// <summary>One saved point in the history list on the right.</summary>
public sealed class HistoryPoint(Snapshot snapshot, DateTime nowLocal)
{
    public Snapshot Snapshot { get; } = snapshot;
    public DateTime Local { get; } = snapshot.CreatedUtc.ToLocalTime();
    public string Day => TimelineText.Day(Local, nowLocal);
    public string Time => Local.ToString("HH:mm");
    public string When => TimelineText.When(Local, nowLocal);
}

/// <summary>A protected folder in the list on the left.</summary>
public sealed class ProtectedFolder(string path)
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } n ? n : Path;
    public bool Missing => !Directory.Exists(Path);
    public string Tooltip => Missing ? Path + " (not found: it may have been moved or deleted)" : Path;
}

/// <summary>One file or folder in the list, in its section (deleted, changed, unchanged, new).</summary>
public sealed class ItemRow(DiffEntry entry)
{
    public DiffEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public string Icon => Entry.IsDirectory ? "" : ""; // Segoe Fluent Icons: folder, document

    /// <summary>Group heading; the number keeps the sections in this order.</summary>
    public string Section => Entry.Change switch
    {
        ChangeKind.DeletedSince => "1 Deleted since then",
        ChangeKind.Changed => "2 Changed since then",
        ChangeKind.Unchanged => "3 Same as now",
        _ => "4 Added later (not in this version)",
    };

    public string Details
    {
        get
        {
            var e = Entry.Then ?? Entry.Now!;
            if (Entry.IsDirectory) return "Folder";
            return TimelineText.Size(e.Size) + " · modified " + e.LastWriteUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm");
        }
    }

    public bool CanRestore => Entry.Change is ChangeKind.DeletedSince or ChangeKind.Changed;
    public string RestoreLabel => Entry.Change == ChangeKind.DeletedSince ? "Restore" : "Restore old version";
    public bool CanOpenOld => !Entry.IsDirectory && Entry.Then is not null;
    public bool CanOpenFolder => Entry.IsDirectory;
    public double Opacity => Entry.Change == ChangeKind.AddedSince ? 0.5 : 1.0;
}

public sealed class BrowserViewModel : Observable
{
    private readonly IFolderReader _live = new FileSystemFolderReader();
    private AppConfig _cfg = AppConfig.Load(AppConfig.DefaultPath);
    private AgentState _state = AgentState.Empty;
    private HistoryStore? _store;
    private long _used, _limit;
    private string _folder = "";
    private HistoryPoint? _selected;
    private string _heading = "", _summary = "";
    private string? _error, _notice;
    private bool _showUnchanged = true, _saving;

    public ObservableCollection<HistoryPoint> History { get; } = [];
    public ObservableCollection<ItemRow> Rows { get; } = [];
    public ObservableCollection<ProtectedFolder> Folders { get; } = [];

    public AppConfig Config => _cfg;

    // ----- where we are -----
    public string Folder { get => _folder; private set => Set(ref _folder, value); }
    public string FolderName => Path.GetFileName(Folder.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : Folder;
    public ProtectedFolder? ProtectedRoot => Folders.FirstOrDefault(f => PathRules.IsInside(f.Path, Folder));
    public bool IsProtected => ProtectedRoot is not null;
    public bool NotProtected => Folder.Length > 0 && !IsProtected && Folders.Count > 0;

    // ----- status -----
    public bool HasFolders => Folders.Count > 0;
    public bool ShowWelcome => Folders.Count == 0;
    public bool Saving { get => _saving; private set { Set(ref _saving, value); Raise(nameof(NotSaving)); } }
    public bool NotSaving => !Saving;
    public string StatusText
    {
        get
        {
            if (Folders.Count == 0) return "No folders are protected yet.";
            var n = Folders.Count == 1 ? "1 folder" : $"{Folders.Count} folders";
            var last = _state.LastSaveUtc is { } t ? "last change saved " + TimelineText.When(t.ToLocalTime(), DateTime.Now) : "nothing saved yet";
            return $"Protecting {n}, checked every {Every(_cfg.Interval)}: {last}.";
        }
    }
    public string StatusDetail
    {
        get
        {
            var where = $"History is kept in {_cfg.HistoryPath}";
            var use = _limit > 0 ? $", using {TimelineText.Size(_used)} of up to {TimelineText.Size(_limit)}" : $", using {TimelineText.Size(_used)}";
            var err = _state.LastError is { Length: > 0 } e ? " · " + e : "";
            var skipped = _state.LastSkipped > 0 ? $" · {_state.LastSkipped} files were in use and will be saved next time" : "";
            return where + use + "." + skipped + err;
        }
    }

    // ----- messages -----
    public string? Error { get => _error; set { Set(ref _error, value); Raise(nameof(HasError)); if (value is not null) Notice = null; } }
    public bool HasError => !string.IsNullOrEmpty(Error);
    public string? Notice { get => _notice; set { Set(ref _notice, value); Raise(nameof(HasNotice)); } }
    public bool HasNotice => !string.IsNullOrEmpty(Notice);
    public string? LastRestoredPath { get; private set; }

    // ----- what is shown -----
    public HistoryPoint? Selected { get => _selected; set { Set(ref _selected, value); Refresh(); } }
    public string Heading { get => _heading; private set => Set(ref _heading, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool HasHistory => IsProtected && History.Count > 0;
    public bool NoHistory => IsProtected && History.Count == 0;
    public bool ShowUnchanged { get => _showUnchanged; set { Set(ref _showUnchanged, value); Refresh(); } }

    public void Load()
    {
        _cfg = AppConfig.Load(AppConfig.DefaultPath);
        if (_cfg.HistoryPath.Length == 0)
        {
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => (d.RootDirectory.FullName, d.AvailableFreeSpace, IsSystem: string.Equals(d.RootDirectory.FullName, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)));
            _cfg = _cfg with { HistoryPath = AppConfig.SuggestHistoryPath(drives, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) };
        }
        _state = AgentState.Load(AgentState.DefaultPath);
        _store = new HistoryStore(_cfg.HistoryPath);
        _used = SafeUsed();
        _limit = Saver.Limit(_cfg, Agent.DriveSize);
        Folders.Clear();
        foreach (var f in _cfg.Folders) Folders.Add(new ProtectedFolder(f));
        if (Folder.Length == 0 && Folders.Count > 0) Folder = Folders[0].Path;
        RebuildHistory();
    }

    // ----- folders -----
    public string? AddFolder(string path)
    {
        if (_cfg.CheckNewFolder(path) is { } problem) return problem;
        Save(_cfg.WithFolder(path));
        Load();
        Navigate(path.TrimEnd('\\', '/'));
        _ = Startup.EnableAsync();
        Agent.EnsureRunning();
        return null;
    }

    public void RemoveFolder(ProtectedFolder f)
    {
        Save(_cfg.WithoutFolder(f.Path));
        Load();
        Notice = $"\"{f.Name}\" is no longer protected. Its existing history stays until it ages out or you free up space.";
    }

    public void ApplySettings(AppConfig updated)
    {
        var moved = !string.Equals(updated.HistoryPath, _cfg.HistoryPath, StringComparison.OrdinalIgnoreCase);
        Save(updated);
        Load();
        Notice = moved ? $"History will be kept in {updated.HistoryPath} from the next save. Earlier history stays in the old place." : "Settings saved.";
    }

    private void Save(AppConfig c)
    {
        _cfg = c;
        try { c.Save(AppConfig.DefaultPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error = "Couldn't save settings: " + e.Message; }
    }

    // ----- navigation -----
    public void Navigate(string folder)
    {
        var f = folder.Trim().TrimEnd('\\', '/');
        Folder = f.Length == 2 && f[1] == ':' ? f + "\\" : f;
        RebuildHistory(Selected?.Snapshot.CreatedUtc);
    }

    public void Up()
    {
        var parent = Path.GetDirectoryName(Folder.TrimEnd('\\', '/'));
        if (!string.IsNullOrEmpty(parent)) Navigate(parent);
    }

    public string LivePathOf(ItemRow row) => Path.Combine(Folder, row.Name);

    // ----- actions -----
    public async Task SaveNowAsync()
    {
        Saving = true;
        try
        {
            var cfg = _cfg;
            var r = await Task.Run(() => Agent.SaveNow(cfg));
            Load();
            Selected = History.FirstOrDefault();
            Error = null;
            if (r is null) Notice = "A save is already running in the background. It will show up here when it's done.";
            else if (r.Created is null) Notice = "Nothing has changed since the last save, so there's nothing new to keep.";
            else Notice = r.CopiedFiles == 0 ? "Saved." : $"Saved. {r.CopiedFiles} new or changed files ({TimelineText.Size(r.CopiedBytes)}) copied to history.";
        }
        finally { Saving = false; }
    }

    public async Task FreeUpAsync(bool all)
    {
        if (_store is null) return;
        var keepAfter = all ? (DateTime?)null : DateTime.Today.ToUniversalTime();
        var store = _store;
        var freed = await Task.Run(() =>
        {
            using var m = new Mutex(false, Saver.MutexName);
            if (!m.WaitOne(TimeSpan.FromSeconds(30))) return -1L;
            try
            {
                foreach (var s in DiskGuard.ToFreeUp(store.List(), keepAfter)) store.Delete(s.Id);
                return store.CollectGarbage();
            }
            finally { m.ReleaseMutex(); }
        });
        Load();
        if (freed < 0) { Error = "A save is running. Try again in a minute."; return; }
        Error = null;
        Notice = $"Freed {TimelineText.Size(freed)}. History now uses {TimelineText.Size(_used)}.";
    }

    public void Restore(ItemRow row, string? toFolder)
    {
        if (_store is null || Selected is null) return;
        try
        {
            var live = LivePathOf(row);
            var wanted = toFolder is null ? live : Path.Combine(toFolder, row.Name);
            var target = RestorePlanner.ChooseTarget(row.IsDirectory ? wanted.TrimEnd('\\') + "\\" : wanted, Selected.Local,
                p => File.Exists(p.TrimEnd('\\')) || Directory.Exists(p.TrimEnd('\\'))).TrimEnd('\\');
            _store.Restore(Selected.Snapshot.Id, live, target);
            LastRestoredPath = target;
            Error = null;
            Notice = !string.Equals(Path.GetFileName(target), row.Name, StringComparison.OrdinalIgnoreCase)
                ? $"Restored as \"{Path.GetFileName(target)}\", next to the current one, so nothing was overwritten."
                : $"Restored \"{row.Name}\" to {Path.GetDirectoryName(target)}.";
            Refresh();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = $"Couldn't restore \"{row.Name}\": {e.Message}";
        }
    }

    /// <summary>Copies the old version to a temp folder (history copies are read-only) and returns that path, to open it.</summary>
    public string? CopyOldVersionForViewing(ItemRow row)
    {
        if (_store is null || Selected is null || _store.ContentOf(Selected.Snapshot.Id, LivePathOf(row)) is not { } src) return null;
        var dir = Path.Combine(Path.GetTempPath(), "TimeMachine", Selected.Local.ToString("yyyy-MM-dd HH.mm"));
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, row.Name);
        if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
        File.Copy(src, dest, overwrite: true);
        File.SetAttributes(dest, FileAttributes.ReadOnly);
        return dest;
    }

    // ----- internals -----
    private void RebuildHistory(DateTime? keepUtc = null)
    {
        var now = DateTime.Now;
        History.Clear();
        if (_store is not null && IsProtected)
            foreach (var s in SafeList().OrderByDescending(s => s.CreatedUtc)) History.Add(new HistoryPoint(s, now));
        Raise(nameof(FolderName), nameof(ProtectedRoot), nameof(IsProtected), nameof(NotProtected), nameof(HasHistory), nameof(NoHistory),
              nameof(HasFolders), nameof(ShowWelcome), nameof(StatusText), nameof(StatusDetail));
        _selected = null;
        Selected = (keepUtc is { } k ? History.FirstOrDefault(h => h.Snapshot.CreatedUtc == k) : null) ?? History.FirstOrDefault();
        if (Selected is null)
        {
            Rows.Clear();
            Heading = FolderName;
            Summary = !IsProtected ? "" : "The first save is on its way. Click Save now to make one right away.";
        }
    }

    private void Refresh()
    {
        Rows.Clear();
        if (Selected is not { } c || _store is null) return;
        Heading = $"{FolderName} as it was {c.When}";
        IReadOnlyList<FolderEntry>? then;
        try { then = _store.ListFolder(c.Snapshot.Id, Folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Summary = "Couldn't read this save: " + e.Message;
            return;
        }
        if (then is null) { Summary = "This folder didn't exist yet at that time. Pick a later time."; return; }
        var diff = FolderDiff.Compare(then, _live.List(Folder));
        var (d, ch, a) = FolderDiff.Count(diff);
        Summary = TimelineText.Summary(d, ch, a) + (d + ch == 0 ? " Pick an earlier time on the right to look further back." : "");
        foreach (var e in diff.OrderBy(e => new ItemRow(e).Section, StringComparer.Ordinal))
        {
            if (!_showUnchanged && e.Change is ChangeKind.Unchanged or ChangeKind.AddedSince) continue;
            Rows.Add(new ItemRow(e));
        }
    }

    private IReadOnlyList<Snapshot> SafeList()
    {
        try { return _store!.List(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error = "Couldn't open history: " + e.Message; return []; }
    }

    private long SafeUsed()
    {
        try { return _store!.UsedBytes(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static string Every(TimeSpan t) => t.TotalMinutes switch
    {
        < 60 => $"{t.TotalMinutes:0} minutes",
        60 => "hour",
        < 1440 => $"{t.TotalHours:0} hours",
        _ => "day",
    };
}
