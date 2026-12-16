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
    public string Note => Snapshot.Owned ? "" : "Windows restore point";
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
            var when = e.LastWriteUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm");
            return Entry.IsDirectory ? "Folder · modified " + when : TimelineText.Size(e.Size) + " · modified " + when;
        }
    }

    /// <summary>Only things that are gone or different now are worth restoring.</summary>
    public bool CanRestore => Entry.Change is ChangeKind.DeletedSince or ChangeKind.Changed;
    public string RestoreLabel => Entry.Change == ChangeKind.DeletedSince ? "Restore" : "Restore old version";
    public bool CanOpenOld => !Entry.IsDirectory && Entry.Then is not null;
    public bool CanOpenFolder => Entry.IsDirectory && Entry.Now is not null;
    public double Opacity => Entry.Change == ChangeKind.AddedSince ? 0.5 : 1.0;
}

public sealed class BrowserViewModel : Observable
{
    private readonly IFolderReader _reader = new FileSystemFolderReader();
    private List<Snapshot> _all = [];
    private ServiceStatus? _status;
    private string? _serviceError;
    private string _folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private HistoryPoint? _selected;
    private string _heading = "";
    private string _summary = "";
    private string? _error, _notice;
    private bool _showUnchanged = true;

    public ObservableCollection<HistoryPoint> History { get; } = [];
    public ObservableCollection<ItemRow> Rows { get; } = [];

    // ----- folder -----
    public string Folder { get => _folder; private set => Set(ref _folder, value); }
    public string Drive => SnapshotPaths.VolumeOf(Folder) ?? "";
    public string FolderName => Path.GetFileName(Folder.TrimEnd('\\')) is { Length: > 0 } n ? n : Folder;

    // ----- status line at the top -----
    public bool ServiceDown => _status is null;
    public bool HistoryOn => _status?.ProtectedVolumes.Contains(Drive, StringComparer.OrdinalIgnoreCase) == true;
    public bool HistoryOff => _status is not null && !HistoryOn;
    public string StatusText
    {
        get
        {
            if (_status is null) return "Time Machine's background service isn't running, so no history is being saved.";
            if (!HistoryOn) return $"History is off for drive {Drive.TrimEnd('\\')}. Nothing on it is being saved.";
            var last = _all.Where(s => string.Equals(s.Volume, Drive, StringComparison.OrdinalIgnoreCase)).Select(s => (DateTime?)s.CreatedUtc).Max();
            var lastText = last is { } l ? "last saved " + TimelineText.When(l.ToLocalTime(), DateTime.Now) : "nothing saved yet";
            var usage = Usage is { Length: > 0 } u ? $", using {u}" : "";
            return $"History is on for drive {Drive.TrimEnd('\\')}: saved every hour, {lastText}{usage}.";
        }
    }

    /// <summary>"3.2 GB of up to 47 GB" for the current drive, or "" when unknown.</summary>
    public string Usage => _status?.Storage.FirstOrDefault(x => string.Equals(x.Volume, Drive, StringComparison.OrdinalIgnoreCase)) is { } st
        ? $"{TimelineText.Size(st.UsedBytes)} of up to {TimelineText.Size(st.MaxBytes)}" : "";
    public ServiceStatus? Status => _status;

    /// <summary>Shown once, when the service is running but no drive has history yet.</summary>
    public bool ShowWelcome => _status is { ProtectedVolumes.Count: 0 };

    // ----- messages -----
    public string? Error { get => _error; set { Set(ref _error, value); Raise(nameof(HasError)); if (value is not null) Notice = null; } }
    public bool HasError => !string.IsNullOrEmpty(Error);
    public string? Notice { get => _notice; set { Set(ref _notice, value); Raise(nameof(HasNotice)); } }
    public bool HasNotice => !string.IsNullOrEmpty(Notice);
    public string? LastRestoredPath { get; private set; }

    // ----- what is shown -----
    public HistoryPoint? Selected
    {
        get => _selected;
        set { Set(ref _selected, value); Refresh(); }
    }
    public string Heading { get => _heading; private set => Set(ref _heading, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool HasHistory => History.Count > 0;
    public bool NoHistory => History.Count == 0;
    public string NoHistoryText => HistoryOn
        ? "The first save is on its way. Click Save now to take one right away."
        : "Turn history on and Time Machine will save this drive every hour, so you can come back here and get files back.";

    public bool ShowUnchanged { get => _showUnchanged; set { Set(ref _showUnchanged, value); Refresh(); } }

    public async Task LoadAsync()
    {
        var r = await ServiceClient.SendAsync(new Request(Command.ListSnapshots));
        _all = r.Ok ? r.Snapshots?.ToList() ?? [] : [];
        var s = await ServiceClient.SendAsync(new Request(Command.Status));
        _status = s.Ok ? s.Status : null;
        _serviceError = s.Ok ? null : s.Error;
        RebuildHistory();
    }

    public void Navigate(string folder)
    {
        var f = folder.Trim().TrimEnd('\\');
        Folder = f.Length == 2 && f[1] == ':' ? f + "\\" : f;
        var keep = Selected?.Snapshot.CreatedUtc;
        RebuildHistory(keep);
    }

    public void Up()
    {
        var parent = Path.GetDirectoryName(Folder.TrimEnd('\\'));
        if (!string.IsNullOrEmpty(parent)) Navigate(parent);
    }

    public string? SnapshotPathOf(ItemRow row) => Selected is { } c ? SnapshotPaths.Map(c.Snapshot, Path.Combine(Folder, row.Name)) : null;
    public string LivePathOf(ItemRow row) => Path.Combine(Folder, row.Name);

    public async Task SaveNowAsync()
    {
        var r = await ServiceClient.SendAsync(new Request(Command.SnapshotNow, Drive));
        if (!r.Ok) { Error = r.Error; return; }
        await LoadAsync();
        Selected = History.FirstOrDefault();
        Error = null;
        Notice = "Saved. This is now the newest point in the history.";
    }

    public async Task TurnOnAsync(string? drive = null)
    {
        var r = await ServiceClient.SendAsync(new Request(Command.Protect, drive ?? Drive));
        if (!r.Ok) { Error = r.Error; return; }
        await LoadAsync();
        Error = null;
        Notice = $"History is on for drive {(drive ?? Drive).TrimEnd('\\')}. The first save is done; the next ones happen every hour.";
    }

    public async Task FreeUpAsync(bool all)
    {
        var keepAfter = all ? (DateTime?)null : DateTime.Today.ToUniversalTime();
        var before = _status?.Storage.FirstOrDefault(x => string.Equals(x.Volume, Drive, StringComparison.OrdinalIgnoreCase))?.UsedBytes;
        var r = await ServiceClient.SendAsync(new Request(Command.FreeUp, Drive, KeepAfterUtc: keepAfter));
        await LoadAsync();
        if (!r.Ok) { Error = r.Error; return; }
        var after = _status?.Storage.FirstOrDefault(x => string.Equals(x.Volume, Drive, StringComparison.OrdinalIgnoreCase))?.UsedBytes;
        Error = null;
        Notice = before is { } b && after is { } a && b > a
            ? $"Freed {TimelineText.Size(b - a)}. History now uses {TimelineText.Size(a)}."
            : all ? "Deleted all of Time Machine's saves on this drive." : "Deleted the saves from before today.";
    }

    public async Task SetExclusionsAsync(IReadOnlyList<string> folders, bool useDefaults)
    {
        var r = await ServiceClient.SendAsync(new Request(Command.SetExclusions, Folders: folders, UseDefaultExclusions: useDefaults));
        await LoadAsync();
        if (!r.Ok) { Error = r.Error; return; }
        Error = null;
        Notice = "Saved. New saves will leave those folders out.";
    }

    public void Restore(ItemRow row, string? toFolder)
    {
        var src = SnapshotPathOf(row);
        if (src is null || Selected is null) { Error = "This item isn't in the saved version."; return; }
        try
        {
            var target = toFolder is null ? LivePathOf(row) : Path.Combine(toFolder, row.Name);
            var done = Restorer.Restore(src, target, row.IsDirectory, Selected.Local);
            LastRestoredPath = done;
            Error = null;
            var renamed = !string.Equals(Path.GetFileName(done), row.Name, StringComparison.OrdinalIgnoreCase);
            Notice = renamed
                ? $"Restored as \"{Path.GetFileName(done)}\", next to the current one, so nothing was overwritten."
                : $"Restored \"{row.Name}\" to {Path.GetDirectoryName(done)}.";
            Refresh();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = $"Couldn't restore \"{row.Name}\": {e.Message}";
        }
    }

    /// <summary>Copies the old version to a temp folder (the saved copy is read-only) and returns that path, to open it.</summary>
    public string? CopyOldVersionForViewing(ItemRow row)
    {
        var src = SnapshotPathOf(row);
        if (src is null || Selected is null) return null;
        var dir = Path.Combine(Path.GetTempPath(), "TimeMachine", Selected.Local.ToString("yyyy-MM-dd HH.mm"));
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, row.Name);
        File.Copy(src, dest, overwrite: true);
        File.SetAttributes(dest, FileAttributes.ReadOnly);
        return dest;
    }

    private void RebuildHistory(DateTime? keepUtc = null)
    {
        var now = DateTime.Now;
        History.Clear();
        foreach (var s in _all.Where(s => string.Equals(s.Volume, Drive, StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => s.CreatedUtc))
            History.Add(new HistoryPoint(s, now));
        Raise(nameof(Drive), nameof(FolderName), nameof(HasHistory), nameof(NoHistory), nameof(NoHistoryText),
              nameof(ServiceDown), nameof(HistoryOn), nameof(HistoryOff), nameof(StatusText), nameof(ShowWelcome), nameof(Usage), nameof(Status));
        if (_status is null && _serviceError is not null) Error = _serviceError;
        // Stay on the same moment when moving between folders; otherwise start at the newest.
        _selected = null;
        Selected = (keepUtc is { } k ? History.FirstOrDefault(h => h.Snapshot.CreatedUtc == k) : null) ?? History.FirstOrDefault();
        if (Selected is null) { Rows.Clear(); Heading = FolderName; Summary = ""; }
    }

    private void Refresh()
    {
        Rows.Clear();
        var c = Selected;
        if (c is null) return;
        Heading = $"{FolderName} as it was {c.When}";
        var thenPath = SnapshotPaths.Map(c.Snapshot, Folder);
        var then = thenPath is null ? null : _reader.List(thenPath);
        var now = _reader.List(Folder);
        if (then is null)
        {
            Summary = "This folder didn't exist yet at that time, or you don't have access to it. Pick a later time.";
            return;
        }
        var diff = FolderDiff.Compare(then, now);
        var (d, ch, a) = FolderDiff.Count(diff);
        Summary = TimelineText.Summary(d, ch, a) + (d + ch == 0 ? " Pick an earlier time on the right to look further back." : "");
        foreach (var e in diff.OrderBy(e => new ItemRow(e).Section, StringComparer.Ordinal))
        {
            if (!_showUnchanged && e.Change is ChangeKind.Unchanged or ChangeKind.AddedSince) continue;
            Rows.Add(new ItemRow(e));
        }
    }
}
