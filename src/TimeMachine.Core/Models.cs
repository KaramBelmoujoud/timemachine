namespace TimeMachine.Core;

/// <summary>One shadow copy of one volume.</summary>
/// <param name="Id">The VSS shadow id, e.g. "{9c1b...}".</param>
/// <param name="Volume">The volume's root as the user sees it, e.g. "C:\".</param>
/// <param name="DeviceObject">Where its files are readable, e.g. "\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy12".</param>
/// <param name="CreatedUtc">When the snapshot was taken.</param>
/// <param name="Owned">True when Time Machine took it (and may prune it). System Restore and other tools' snapshots are never deleted.</param>
public sealed record Snapshot(string Id, string Volume, string DeviceObject, DateTime CreatedUtc, bool Owned);

/// <summary>A file or folder inside one folder listing.</summary>
public sealed record FolderEntry(string Name, bool IsDirectory, long Size, DateTime LastWriteUtc);

/// <summary>How an item in a snapshot compares with the same item now.</summary>
public enum ChangeKind
{
    /// <summary>Same size and time as now.</summary>
    Unchanged,
    /// <summary>Still exists, but its size or time differs.</summary>
    Changed,
    /// <summary>Existed then, gone now: the one people come to restore.</summary>
    DeletedSince,
    /// <summary>Exists now but not in the snapshot (shown faded, cannot be restored from this point).</summary>
    AddedSince,
}

public sealed record DiffEntry(string Name, bool IsDirectory, ChangeKind Change, FolderEntry? Then, FolderEntry? Now);
