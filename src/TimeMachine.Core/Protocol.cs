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

public enum Command { Status, ListSnapshots, SnapshotNow, Protect, Unprotect }

/// <param name="Volume">For SnapshotNow, Protect and Unprotect: e.g. "C:\".</param>
public sealed record Request(Command Command, string? Volume = null);

public sealed record Response(bool Ok, string? Error = null, IReadOnlyList<Snapshot>? Snapshots = null, ServiceStatus? Status = null);

/// <param name="ProtectedVolumes">Volumes the service snapshots on schedule.</param>
/// <param name="NextSnapshotUtc">When the next scheduled snapshot is due.</param>
public sealed record ServiceStatus(IReadOnlyList<string> ProtectedVolumes, TimeSpan Interval, DateTime? LastSnapshotUtc, DateTime? NextSnapshotUtc, string? LastError);

[JsonSourceGenerationOptions(UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Request))]
[JsonSerializable(typeof(Response))]
[JsonSerializable(typeof(ServiceConfig))]
internal partial class ProtocolJson : JsonSerializerContext;
