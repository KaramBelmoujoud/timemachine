using System.Text.Json;
using System.Text.Json.Serialization;

namespace TimeMachine.Core;

/// <summary>
/// The app talks to the service over one named pipe, one JSON object per line.
/// The service only hands out snapshot metadata and takes snapshots; it never reads or returns file contents.
/// The app reads files from the snapshot itself, with the signed-in user's own NTFS permissions.
/// </summary>
public static class Protocol
{
    public const string PipeName = "TimeMachine.v1";

    public static string Write(Request r) => JsonSerializer.Serialize(r, ProtocolJson.Default.Request);
    public static string Write(Response r) => JsonSerializer.Serialize(r, ProtocolJson.Default.Response);
    public static Request? ReadRequest(string line) => Safe(() => JsonSerializer.Deserialize(line, ProtocolJson.Default.Request));
    public static Response? ReadResponse(string line) => Safe(() => JsonSerializer.Deserialize(line, ProtocolJson.Default.Response));

    private static T? Safe<T>(Func<T?> f) where T : class
    {
        try { return f(); } catch (JsonException) { return null; }
    }
}

public enum Command { Status, ListSnapshots, SnapshotNow, Protect, Unprotect, FreeUp, SetExclusions }

/// <param name="Volume">For SnapshotNow, Protect, Unprotect and FreeUp: e.g. "C:\".</param>
/// <param name="KeepAfterUtc">For FreeUp: keep saves taken after this; null deletes all of Time Machine's saves on the volume.</param>
/// <param name="Folders">For SetExclusions: the user's own folders to skip.</param>
/// <param name="UseDefaultExclusions">For SetExclusions: also skip game libraries and installed apps.</param>
public sealed record Request(Command Command, string? Volume = null, DateTime? KeepAfterUtc = null,
    IReadOnlyList<string>? Folders = null, bool? UseDefaultExclusions = null);

public sealed record Response(bool Ok, string? Error = null, IReadOnlyList<Snapshot>? Snapshots = null, ServiceStatus? Status = null);

/// <param name="ProtectedVolumes">Volumes the service snapshots on schedule.</param>
/// <param name="NextSnapshotUtc">When the next scheduled snapshot is due.</param>
public sealed record ServiceStatus(IReadOnlyList<string> ProtectedVolumes, TimeSpan Interval, DateTime? LastSnapshotUtc, DateTime? NextSnapshotUtc, string? LastError)
{
    /// <summary>How much space history uses per protected volume.</summary>
    public IReadOnlyList<VolumeStorage> Storage { get; init; } = [];
    public IReadOnlyList<string> ExcludedFolders { get; init; } = [];
    public bool UseDefaultExclusions { get; init; } = true;
    public IReadOnlyList<string> DefaultExclusions { get; init; } = [];
}

/// <param name="UsedBytes">Space the saves take now.</param>
/// <param name="MaxBytes">The most they may take.</param>
public sealed record VolumeStorage(string Volume, long UsedBytes, long MaxBytes);

[JsonSourceGenerationOptions(UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Response))]
[JsonSerializable(typeof(ServiceConfig))]
internal partial class ProtocolJson : JsonSerializerContext;
