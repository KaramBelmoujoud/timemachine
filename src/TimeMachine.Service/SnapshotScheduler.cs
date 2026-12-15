using TimeMachine.Core;

namespace TimeMachine.Service;

/// <summary>Takes a snapshot of each protected volume every interval, then prunes the ones it took.</summary>
public sealed class SnapshotScheduler(ISnapshotSource vss, ILogger<SnapshotScheduler> log) : BackgroundService
{
    public static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TimeMachine", "config.json");
    public const int StoragePercent = 10;
    private static readonly TimeSpan ManualCooldown = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private ServiceConfig _config = ServiceConfig.Load(ConfigPath);
    private DateTime? _last, _next, _lastManual;
    private string? _lastError;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        // First run soon after start, then on the interval.
        _next = DateTime.UtcNow.AddMinutes(1);
        while (!stop.IsCancellationRequested)
        {
            var wait = (_next ?? DateTime.UtcNow) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, stop).ConfigureAwait(false);
            RunOnce();
            _next = DateTime.UtcNow + _config.Interval;
        }
    }

    public void RunOnce()
    {
        lock (_gate)
        {
            foreach (var v in _config.ProtectedVolumes) TryTake(v);
            Prune();
        }
    }

    public Response SnapshotNow(string? volume)
    {
        lock (_gate)
        {
            if (_lastManual is { } t && DateTime.UtcNow - t < ManualCooldown)
                return new Response(false, "A snapshot was just taken. Try again in a few minutes.");
            var volumes = volume is null ? _config.ProtectedVolumes : [volume];
            if (volumes.Count == 0) return new Response(false, "No drive is protected yet.");
            foreach (var v in volumes)
            {
                if (!_config.ProtectedVolumes.Contains(v, StringComparer.OrdinalIgnoreCase)) return new Response(false, $"{v} is not protected.");
                if (!TryTake(v)) return new Response(false, _lastError);
            }
            _lastManual = DateTime.UtcNow;
            Prune();
            return new Response(true, Snapshots: ListSnapshots());
        }
    }

    public Response Protect(string? volume, bool on)
    {
        var v = volume is null ? null : SnapshotPaths.VolumeOf(volume);
        if (v is null) return new Response(false, "Pick a drive such as C:.");
        lock (_gate)
        {
            try
            {
                if (on) vss.EnsureStorage(v, StoragePercent);
                var vols = new List<string>(_config.ProtectedVolumes.Where(x => !string.Equals(x, v, StringComparison.OrdinalIgnoreCase)));
                if (on) vols.Add(v);
                _config = _config with { ProtectedVolumes = vols };
                _config.Save(ConfigPath);
                if (on && TryTake(v))
                {
                    try { vss.EnsureStorage(v, StoragePercent); } // sets the cap now that the storage area exists
                    catch (Exception e) { log.LogWarning(e, "Setting the storage cap on {Volume} failed", v); }
                }
                return new Response(true, Status: Status());
            }
            catch (Exception e)
            {
                log.LogError(e, "Protect {Volume} failed", v);
                return new Response(false, e.Message);
            }
        }
    }

    public IReadOnlyList<Snapshot> ListSnapshots()
    {
        var owned = new HashSet<string>(_config.OwnedSnapshotIds, StringComparer.OrdinalIgnoreCase);
        return vss.List().Select(s => s with { Owned = owned.Contains(s.Id) }).ToList();
    }

    public ServiceStatus Status() => new(_config.ProtectedVolumes, _config.Interval, _last, _next, _lastError);

    private bool TryTake(string volume)
    {
        try
        {
            var id = vss.Create(volume);
            _config = _config with { OwnedSnapshotIds = [.. _config.OwnedSnapshotIds, id] };
            _config.Save(ConfigPath);
            _last = DateTime.UtcNow;
            _lastError = null;
            return true;
        }
        catch (Exception e)
        {
            _lastError = e.Message;
            log.LogError(e, "Snapshot of {Volume} failed", volume);
            return false;
        }
    }

    private void Prune()
    {
        try
        {
            var all = ListSnapshots();
            foreach (var s in Retention.ToDelete(all, DateTime.UtcNow, RetentionPolicy.Default))
                vss.Delete(s.Id);
            // Forget ids that no longer exist (deleted by us, by Windows when storage filled up, or by the user).
            var alive = vss.List().Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _config = _config with { OwnedSnapshotIds = _config.OwnedSnapshotIds.Where(alive.Contains).ToList() };
            _config.Save(ConfigPath);
        }
        catch (Exception e)
        {
            log.LogError(e, "Pruning failed");
        }
    }
}
