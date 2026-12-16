namespace TimeMachine.Core;

/// <summary>
/// One run of "save now": save the protected folders, then thin and trim history. Used by the background saver every hour
/// and by the Save now button; a named mutex keeps two runs from touching the store at once.
/// </summary>
public static class Saver
{
    public const string MutexName = @"Local\TimeMachine.Store";

    /// <summary>The size limit in bytes: the configured one, or 10% of the drive history is on.</summary>
    public static long Limit(AppConfig cfg, Func<string, long> driveSize)
    {
        if (cfg.MaxBytes > 0) return cfg.MaxBytes;
        var vol = PathRules.VolumeOf(cfg.HistoryPath) ?? Path.GetPathRoot(cfg.HistoryPath) ?? "";
        var total = vol.Length > 0 ? driveSize(vol) : 0;
        return total > 0 ? total / 10 : 0;
    }

    public static SaveResult Run(AppConfig cfg, DateTime nowUtc, Func<string, long> driveSize, CancellationToken ct = default)
    {
        if (cfg.Folders.Count == 0 || cfg.HistoryPath.Length == 0) return new SaveResult(null, 0, 0, []);
        var store = new HistoryStore(cfg.HistoryPath);
        var result = store.Save(cfg.Folders, cfg.SkipNames, nowUtc, ct);
        store.Prune(RetentionPolicy.Default, nowUtc, Limit(cfg, driveSize));
        return result;
    }
}
