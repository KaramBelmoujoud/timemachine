using System.Text.Json;

namespace TimeMachine.Core;

/// <summary>The service's settings and the ids of the snapshots it took, kept in %ProgramData%\TimeMachine\config.json.</summary>
public sealed record ServiceConfig
{
    public List<string> ProtectedVolumes { get; init; } = [];
    public int IntervalMinutes { get; init; } = 60;
    /// <summary>Shadow ids Time Machine created. Only these are ever pruned.</summary>
    public List<string> OwnedSnapshotIds { get; init; } = [];
    /// <summary>The user's own folders to leave out of saves.</summary>
    public List<string> ExcludedFolders { get; init; } = [];
    /// <summary>Also leave out game libraries and installed apps (<see cref="Exclusions.Defaults"/>).</summary>
    public bool UseDefaultExclusions { get; init; } = true;

    public IReadOnlyList<string> AllExclusions => [.. (UseDefaultExclusions ? Exclusions.Defaults(ProtectedVolumes) : []), .. ExcludedFolders];

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Clamp(IntervalMinutes, 15, 24 * 60));

    public static ServiceConfig Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            return JsonSerializer.Deserialize(File.ReadAllText(path), ProtocolJson.Default.ServiceConfig) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    /// <summary>Writes via a temp file so a crash never leaves half a config.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, ProtocolJson.Default.ServiceConfig));
        File.Move(tmp, path, overwrite: true);
    }
}
