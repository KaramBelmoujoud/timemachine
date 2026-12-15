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
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One point on the timeline strip.</summary>
public sealed class TimelinePoint(Snapshot snapshot, DateTime nowLocal)
{
    public Snapshot Snapshot { get; } = snapshot;
    public DateTime Local { get; } = snapshot.CreatedUtc.ToLocalTime();
    public string Label => TimelineText.Label(Local, nowLocal);
    public string Tooltip => Label + (Snapshot.Owned ? "" : " (Windows restore point)");
}

/// <summary>One row in the file list.</summary>
public sealed class ItemRow(DiffEntry entry)
{
    public DiffEntry Entry { get; } = entry;
    public string Name => Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public string Icon => Entry.IsDirectory ? "" : ""; // Segoe Fluent Icons: folder, document
    public string Badge => Entry.Change switch
    {
        ChangeKind.DeletedSince => "Deleted since",
        ChangeKind.Changed => "Changed since",
        ChangeKind.AddedSince => "Not there yet",
        _ => "",
    };
    public string Size => Entry.IsDirectory ? "" : TimelineText.Size((Entry.Then ?? Entry.Now)!.Size);
    public string Modified => (Entry.Then ?? Entry.Now)!.LastWriteUtc.ToLocalTime().ToString("g");
    public bool CanRestore => Entry.Change != ChangeKind.AddedSince;
    public double Opacity => Entry.Change == ChangeKind.AddedSince ? 0.45 : 1.0;
}

public sealed class BrowserViewModel : Observable
{
    private readonly IFolderReader _reader = new FileSystemFolderReader();
    private List<Snapshot> _all = [];
    private string _folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    private int _index;
    private string _summary = "";
    private string? _message;
    private bool _onlyChanges;
    private bool _driveProtected = true;
    private List<ItemRow> _allRows = [];
    private ServiceStatus? _status;

    public ObservableCollection<TimelinePoint> Points { get; } = [];
    public ObservableCollection<ItemRow> Rows { get; } = [];

    public string Folder { get => _folder; private set => Set(ref _folder, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public string? Message { get => _message; set { Set(ref _message, value); Raise(nameof(HasMessage)); } }
    public bool HasMessage => !string.IsNullOrEmpty(Message);
    public bool DriveProtected { get => _driveProtected; private set { Set(ref _driveProtected, value); Raise(nameof(DriveNotProtected)); } }
    public bool DriveNotProtected => !DriveProtected;
    public string Drive => SnapshotPaths.VolumeOf(Folder) ?? "";

    public bool OnlyChanges { get => _onlyChanges; set { Set(ref _onlyChanges, value); ApplyFilter(); } }

    /// <summary>Index into <see cref="Points"/>; the newest snapshot is last.</summary>
    public int Index
    {
        get => _index;
        set
        {
            if (Points.Count == 0) return;
            Set(ref _index, Math.Clamp(value, 0, Points.Count - 1));
            Raise(nameof(Current)); Raise(nameof(CurrentLabel));
            Refresh();
        }
    }
    public int MaxIndex => Math.Max(0, Points.Count - 1);
    public TimelinePoint? Current => Points.Count == 0 ? null : Points[Math.Clamp(_index, 0, Points.Count - 1)];
    public string CurrentLabel => Current?.Label ?? "No snapshots yet";

    public async Task LoadAsync()
    {
        var r = await ServiceClient.SendAsync(new Request(Command.ListSnapshots));
        if (!r.Ok) { Message = r.Error; _all = []; }
        else { Message = null; _all = r.Snapshots?.ToList() ?? []; }
        var s = await ServiceClient.SendAsync(new Request(Command.Status));
        _status = s.Ok ? s.Status : null;
        UpdateProtection();
        RebuildPoints();
    }

    public void Navigate(string folder)
    {
        Folder = folder.TrimEnd('\\').Length == 2 ? folder.TrimEnd('\\') + "\\" : folder.TrimEnd('\\');
        Raise(nameof(Drive));
        UpdateProtection();
        RebuildPoints();
    }

    /// <summary>Text of the toolbar button: what protection is for the current folder's drive.</summary>
    public string ProtectionLabel => _status is null ? "Service not running" : DriveProtected ? $"{Drive} protected" : $"Protect {Drive}";
    public bool CanProtect => _status is not null && !DriveProtected;

    private void UpdateProtection()
    {
        // Unknown (service unreachable) shows no blue bar: the red message explains instead.
        DriveProtected = _status is null || _status.ProtectedVolumes.Contains(Drive, StringComparer.OrdinalIgnoreCase);
        Raise(nameof(ProtectionLabel)); Raise(nameof(CanProtect));
    }

    public void Up()
    {
        var parent = Path.GetDirectoryName(Folder.TrimEnd('\\'));
        if (!string.IsNullOrEmpty(parent)) Navigate(parent);
    }

    /// <summary>Path of an item inside the current snapshot, for preview and restore.</summary>
    public string? SnapshotPathOf(ItemRow row)
        => Current is { } c ? SnapshotPaths.Map(c.Snapshot, Path.Combine(Folder, row.Name)) : null;

    public string LivePathOf(ItemRow row) => Path.Combine(Folder, row.Name);

    public async Task<string?> SnapshotNowAsync()
    {
        var r = await ServiceClient.SendAsync(new Request(Command.SnapshotNow, Drive));
        if (!r.Ok) return r.Error;
        await LoadAsync();
        Index = MaxIndex;
        return null;
    }

    public async Task<string?> ProtectDriveAsync()
    {
        var r = await ServiceClient.SendAsync(new Request(Command.Protect, Drive));
        if (!r.Ok) return r.Error;
        await LoadAsync();
        Index = MaxIndex;
        return null;
    }

    private void RebuildPoints()
    {
        var now = DateTime.Now;
        Points.Clear();
        foreach (var s in _all.Where(s => string.Equals(s.Volume, Drive, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.CreatedUtc))
            Points.Add(new TimelinePoint(s, now));
        Raise(nameof(MaxIndex));
        _index = -1;
        Index = MaxIndex;
        if (Points.Count == 0) { Rows.Clear(); _allRows.Clear(); Summary = ""; Raise(nameof(CurrentLabel)); }
    }

    private void Refresh()
    {
        var c = Current;
        if (c is null) return;
        var thenPath = SnapshotPaths.Map(c.Snapshot, Folder);
        var then = thenPath is null ? null : _reader.List(thenPath);
        var now = _reader.List(Folder);
        var diff = FolderDiff.Compare(then, now);
        _allRows = diff.Select(d => new ItemRow(d)).ToList();
        var (d, ch, a) = FolderDiff.Count(diff);
        Summary = then is null ? "This folder didn't exist yet, or you can't open it in this snapshot." : TimelineText.Summary(d, ch, a);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Rows.Clear();
        foreach (var r in _allRows)
            if (!_onlyChanges || r.Entry.Change is ChangeKind.DeletedSince or ChangeKind.Changed) Rows.Add(r);
    }
}
