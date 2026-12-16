using System.Text.Json;

namespace TimeMachine.Core;

/// <summary>What the background saver last did, for the status line. Kept next to the config.</summary>
public sealed record AgentState(DateTime? LastCheckUtc, DateTime? LastSaveUtc, string? LastError, int LastSkipped)
{
    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppConfig.DefaultPath)!, "state.json");

    public static AgentState Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), StoreJson.Default.AgentState) ?? Empty : Empty; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return Empty; }
    }

    public void Save(string path) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(this, StoreJson.Default.AgentState));

    public static AgentState Empty { get; } = new(null, null, null, 0);
}
