using System.Text.Json;
using System.Text.Json.Serialization;

namespace TimeMachine.Core;

/// <summary>What to protect and where history goes. Kept in %LOCALAPPDATA%\TimeMachine\config.json.</summary>
public sealed record AppConfig
{
    /// <summary>The folders Time Machine keeps history for.</summary>
    public List<string> Folders { get; init; } = [];
    /// <summary>Where the copies live. Empty until chosen (see <see cref="SuggestHistoryPath"/>).</summary>
    public string HistoryPath { get; init; } = "";
    public int IntervalMinutes { get; init; } = 60;
    /// <summary>The most space history may use; 0 means 10% of the history drive.</summary>
    public long MaxBytes { get; init; }
    /// <summary>File and folder names never copied (case-insensitive; "*" at the start or end matches anything).</summary>
    public List<string> SkipNames { get; init; } = [.. DefaultSkipNames];

    public static readonly string[] DefaultSkipNames = ["node_modules", "*.tmp", "*.crdownload", "*.part", "*.partial", "~$*", "Thumbs.db", "desktop.ini", ".DS_Store"];

    [JsonIgnore] public TimeSpan Interval => TimeSpan.FromMinutes(Math.Clamp(IntervalMinutes, 15, 24 * 60));

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeMachine", "config.json");

    /// <summary>A folder can be added unless it is a whole drive, overlaps history, or is already covered.</summary>
    public string? CheckNewFolder(string folder)
    {
        if (PathRules.VolumeOf(folder) is null) return "Pick a folder on this PC.";
        var full = folder.TrimEnd('\\', '/');
        if (full.Length <= 2) return "Pick a folder, not a whole drive.";
        if (HistoryPath.Length > 0 && (PathRules.IsInside(full, HistoryPath) || PathRules.IsInside(HistoryPath, full)))
            return "That folder holds the history itself, so it can't be protected.";
        if (Folders.Any(f => PathRules.IsInside(f, full))) return "That folder is already protected (it's inside a protected folder).";
        return null;
    }

    /// <summary>Adds a folder, replacing any protected folders inside it.</summary>
    public AppConfig WithFolder(string folder)
    {
        var full = folder.TrimEnd('\\', '/');
        return this with { Folders = [.. Folders.Where(f => !PathRules.IsInside(full, f)), full] };
    }

    public AppConfig WithoutFolder(string folder)
        => this with { Folders = Folders.Where(f => !string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)).ToList() };

    /// <summary>Best place for history: the fixed drive, other than the system one, with the most free space; else the user's profile.</summary>
    public static string SuggestHistoryPath(IEnumerable<(string Root, long Free, bool IsSystem)> drives, string userProfile)
    {
        var other = drives.Where(d => !d.IsSystem).OrderByDescending(d => d.Free).FirstOrDefault();
        return other.Root is null ? Path.Combine(userProfile, "TimeMachine History") : Path.Combine(other.Root, "TimeMachine History");
    }

    public static bool Matches(string name, IEnumerable<string> patterns)
    {
        foreach (var p in patterns)
        {
            if (p.Length == 0) continue;
            var starStart = p[0] == '*'; var starEnd = p[^1] == '*';
            var core = p.Trim('*');
            if (starStart && starEnd ? name.Contains(core, StringComparison.OrdinalIgnoreCase)
                : starStart ? name.EndsWith(core, StringComparison.OrdinalIgnoreCase)
                : starEnd ? name.StartsWith(core, StringComparison.OrdinalIgnoreCase)
                : name.Equals(core, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static AppConfig Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), StoreJson.Default.AppConfig) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string path) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(this, StoreJson.Default.AppConfig));
}

internal static class AtomicFile
{
    public static void WriteAllText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
