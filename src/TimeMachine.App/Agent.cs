using System.Diagnostics;
using System.IO;
using TimeMachine.Core;

namespace TimeMachine.App;

/// <summary>
/// The background saver: the same exe started without a window (at sign-in, or by the app), saving the protected folders
/// every interval. It runs as the signed-in user, so it needs no admin rights and reads only what the user can read.
/// </summary>
internal static class Agent
{
    public const string Arg = "--agent";
    private const string MutexName = @"Local\TimeMachine.Agent";
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    public static bool IsAgentLaunch(string[] args)
        => args.Any(a => a.Equals(Arg, StringComparison.OrdinalIgnoreCase)) || Startup.LaunchedByStartupTask();

    public static int Run()
    {
        using var mutex = new Mutex(true, MutexName, out var first);
        if (!first) return 0; // already running
        while (true)
        {
            try
            {
                var cfg = AppConfig.Load(AppConfig.DefaultPath);
                var state = AgentState.Load(AgentState.DefaultPath);
                var due = state.LastCheckUtc is not { } last || DateTime.UtcNow - last >= cfg.Interval;
                if (cfg.Folders.Count > 0 && cfg.HistoryPath.Length > 0)
                {
                    GuardDiskSpace(cfg);
                    if (due) SaveNow(cfg);
                }
            }
            catch (Exception e) { Log(e.ToString()); }
            Thread.Sleep(Tick);
        }
    }

    /// <summary>Starts the background saver if it isn't running.</summary>
    public static void EnsureRunning()
    {
        if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return; }
        if (Environment.ProcessPath is { } exe) Process.Start(new ProcessStartInfo(exe, Arg) { UseShellExecute = false })?.Dispose();
    }

    /// <summary>One save, shared by the hourly run and the Save now button. Returns null when another save is running.</summary>
    public static SaveResult? SaveNow(AppConfig cfg)
    {
        using var store = new Mutex(false, Saver.MutexName);
        bool got;
        try { got = store.WaitOne(TimeSpan.Zero); } catch (AbandonedMutexException) { got = true; }
        if (!got) return null;
        try
        {
            if (IsLow(cfg.HistoryPath))
            {
                var s = AgentState.Load(AgentState.DefaultPath);
                (s with { LastCheckUtc = DateTime.UtcNow, LastError = "Skipped: the history drive is almost full. Free up space or move history." }).Save(AgentState.DefaultPath);
                return new SaveResult(null, 0, 0, []);
            }
            var r = Saver.Run(cfg, DateTime.UtcNow, DriveSize);
            var prev = AgentState.Load(AgentState.DefaultPath);
            new AgentState(DateTime.UtcNow, r.Created is not null ? DateTime.UtcNow : prev.LastSaveUtc, null, r.Skipped.Count).Save(AgentState.DefaultPath);
            return r;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var s = AgentState.Load(AgentState.DefaultPath);
            (s with { LastCheckUtc = DateTime.UtcNow, LastError = e.Message }).Save(AgentState.DefaultPath);
            Log(e.ToString());
            return new SaveResult(null, 0, 0, []);
        }
        finally { store.ReleaseMutex(); }
    }

    /// <summary>While the history drive is low on space, delete the oldest save (never the last one).</summary>
    private static void GuardDiskSpace(AppConfig cfg)
    {
        if (!IsLow(cfg.HistoryPath)) return;
        using var mutex = new Mutex(false, Saver.MutexName);
        if (!mutex.WaitOne(TimeSpan.Zero)) return;
        try
        {
            var store = new HistoryStore(cfg.HistoryPath);
            for (var i = 0; i < 20 && IsLow(cfg.HistoryPath); i++)
            {
                if (DiskGuard.NextToDelete(store.List()) is not { } oldest) break;
                store.Delete(oldest.Id);
                store.CollectGarbage();
            }
        }
        finally { mutex.ReleaseMutex(); }
    }

    public static long DriveSize(string root)
    {
        try { return new DriveInfo(root).TotalSize; } catch (Exception e) when (e is IOException or ArgumentException) { return 0; }
    }

    private static bool IsLow(string path)
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(path)!);
            return DiskGuard.IsLow(d.AvailableFreeSpace, d.TotalSize);
        }
        catch (Exception e) when (e is IOException or ArgumentException) { return false; }
    }

    private static void Log(string text)
    {
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(AppConfig.DefaultPath)!, "agent.log");
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:s}] {text}\r\n");
        }
        catch (IOException) { }
    }
}
