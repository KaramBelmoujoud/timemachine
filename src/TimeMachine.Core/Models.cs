namespace TimeMachine.Core;

/// <summary>One saved point in time: the state of every protected folder then.</summary>
/// <param name="Id">The manifest's name, e.g. "20261216T013000Z" (UTC, sortable).</param>
public sealed record Snapshot(string Id, DateTime CreatedUtc)
{
    public const string IdFormat = "yyyyMMdd'T'HHmmss'Z'";

    public static Snapshot? FromId(string id)
        => DateTime.TryParseExact(id, IdFormat, System.Globalization.CultureInfo.InvariantCulture,
               System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t)
           ? new Snapshot(id, DateTime.SpecifyKind(t, DateTimeKind.Utc)) : null;

    public static string IdFor(DateTime utc) => utc.ToUniversalTime().ToString(IdFormat, System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A file or folder inside one folder listing.</summary>
public sealed record FolderEntry(string Name, bool IsDirectory, long Size, DateTime LastWriteUtc);

/// <summary>How an item in a save compares with the same item now.</summary>
public enum ChangeKind
{
    /// <summary>Same size and time as now.</summary>
    Unchanged,
    /// <summary>Still exists, but its size or time differs.</summary>
    Changed,
    /// <summary>Existed then, gone now: the one people come to restore.</summary>
    DeletedSince,
    /// <summary>Exists now but not in the save (shown faded, cannot be restored from this point).</summary>
    AddedSince,
}

public sealed record DiffEntry(string Name, bool IsDirectory, ChangeKind Change, FolderEntry? Then, FolderEntry? Now);
