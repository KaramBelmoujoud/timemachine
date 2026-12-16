using Microsoft.Win32;
using TimeMachine.Core;

namespace TimeMachine.Service;

/// <summary>
/// Takes a snapshot of each protected volume every interval, prunes the ones it took, keeps the skip-folders
/// setting in the registry, and deletes the oldest saves when a drive runs low on space.
/// </summary>
public sealed class SnapshotScheduler(ISnapshotSource vss, ILogger<SnapshotScheduler> log) : BackgroundService
{
    public static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TimeMachine", "config.json");
    public const int StoragePercent = 10;
    private static readonly TimeSpan ManualCooldown = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan GuardInterval = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private ServiceConfig _config = ServiceConfig.Load(ConfigPath);
    private DateTime? _last, _next, _lastManual;
    private string? _lastError;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        lock (_gate) ApplyExclusions();
        _next = DateTime.UtcNow.AddMinutes(1); // first run soon after start
        while (!stop.IsCancellationRequested)
        {
            var wait = (_next ?? DateTime.UtcNow) - DateTime.UtcNow;
            if (wait > GuardInterval) wait = GuardInterval;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, stop).ConfigureAwait(false);
            lock (_gate) GuardDiskSpace();
            if (DateTime.UtcNow < _next) continue;
            RunOnce();
            _next = DateTime.UtcNow + _config.Interval;
        }
    }

    public void RunOnce()
    {
        lock (_gate)
        {
            foreach (var v in _config.ProtectedVolumes)
            {
                if (IsLowOnSpace(v)) { _lastError = $"Skipped the save of {v}: the drive is almost full."; continue; }
                TryTake(v);
            }
            Prune();
        }
    }

    public Response SnapshotNow(string? volume)
    {
        lock (_gate)
        {
            if (_lastManual is { } t && DateTime.UtcNow - t < ManualCooldown)
                return new Response(false, "A save was just made. Try again in a few minutes.");
            var volumes = volume is null ? _config.ProtectedVolumes : [volume];
            if (volumes.Count == 0) return new Response(false, "History isn't on for any drive yet.");
            foreach (var v in volumes)
            {
                if (!_config.ProtectedVolumes.Contains(v, StringComparer.OrdinalIgnoreCase)) return new Response(false, $"History is off for {v}.");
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
                Save(_config with { ProtectedVolumes = vols });
                ApplyExclusions();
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

    /// <summary>"Free up space": deletes Time Machine's own saves on the volume taken before <paramref name="keepAfterUtc"/> (all when null).</summary>
    public Response FreeUp(string? volume, DateTime? keepAfterUtc)
    {
        var v = volume is null ? null : SnapshotPaths.VolumeOf(volume);
        if (v is null) return new Response(false, "Pick a drive such as C:.");
        lock (_gate)
        {
            var doomed = DiskGuard.ToFreeUp(ListSnapshots(), v, keepAfterUtc);
            var failed = 0;
            foreach (var s in doomed)
            {
                try { vss.Delete(s.Id); }
                catch (Exception e) { failed++; log.LogWarning(e, "Deleting {Id} failed", s.Id); }
            }
            Prune();
            return failed == 0
                ? new Response(true, Snapshots: ListSnapshots(), Status: Status())
                : new Response(false, $"{failed} of {doomed.Count} saves couldn't be deleted. Try again in a minute.");
        }
    }

    public Response SetExclusions(IReadOnlyList<string>? folders, bool? useDefaults)
    {
        lock (_gate)
        {
            var clean = (folders ?? _config.ExcludedFolders).Select(Exclusions.Normalize).OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Save(_config with { ExcludedFolders = clean, UseDefaultExclusions = useDefaults ?? _config.UseDefaultExclusions });
            var error = ApplyExclusions();
            return error is null ? new Response(true, Status: Status()) : new Response(false, error);
        }
    }

    public IReadOnlyList<Snapshot> ListSnapshots()
    {
        var owned = new HashSet<string>(_config.OwnedSnapshotIds, StringComparer.OrdinalIgnoreCase);
        return vss.List().Select(s => s with { Owned = owned.Contains(s.Id) }).ToList();
    }

    public ServiceStatus Status()
    {
        IReadOnlyList<VolumeStorage> storage;
        try { storage = vss.Storage(); }
        catch (Exception e) { log.LogWarning(e, "Reading storage use failed"); storage = []; }
        return new(_config.ProtectedVolumes, _config.Interval, _last, _next, _lastError)
        {
            Storage = storage,
            ExcludedFolders = _config.ExcludedFolders,
            UseDefaultExclusions = _config.UseDefaultExclusions,
            DefaultExclusions = Exclusions.Defaults(_config.ProtectedVolumes),
        };
    }

    private void Save(ServiceConfig c)
    {
        _config = c;
        _config.Save(ConfigPath);
    }

    /// <summary>Writes the skip list to FilesNotToSnapshot. Returns an error message, or null.</summary>
    private string? ApplyExclusions()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.CreateSubKey(Exclusions.RegistryKey, writable: true);
            var lines = Exclusions.ToRegistryLines(_config.AllExclusions);
            if (lines.Length == 0) key.DeleteValue(Exclusions.RegistryValueName, throwOnMissingValue: false);
            else key.SetValue(Exclusions.RegistryValueName, lines, RegistryValueKind.MultiString);
            return null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            log.LogError(e, "Writing the skip list failed");
            return "Windows didn't let Time Machine save the list of skipped folders: " + e.Message;
        }
    }

    private static bool IsLowOnSpace(string volume)
    {
        try
        {
            var d = new DriveInfo(volume);
            return DiskGuard.IsLow(d.AvailableFreeSpace, d.TotalSize);
        }
        catch (IOException) { return false; }
    }

    /// <summary>While a protected drive is low on space, delete Time Machine's oldest save on it, one at a time.</summary>
    private void GuardDiskSpace()
    {
        foreach (var v in _config.ProtectedVolumes)
        {
            for (var i = 0; i < 10 && IsLowOnSpace(v); i++)
            {
                var next = DiskGuard.NextToDelete(ListSnapshots().Where(s => string.Equals(s.Volume, v, StringComparison.OrdinalIgnoreCase)));
                if (next is null) break;
                try
                {
                    vss.Delete(next.Id);
                    log.LogInformation("{Volume} is low on space: deleted the save from {When}", v, next.CreatedUtc);
                }
                catch (Exception e) { log.LogWarning(e, "Deleting {Id} for space failed", next.Id); break; }
            }
        }
    }

    private bool TryTake(string volume)
    {
        try
        {
            var id = vss.Create(volume);
            Save(_config with { OwnedSnapshotIds = [.. _config.OwnedSnapshotIds, id] });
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
            Save(_config with { OwnedSnapshotIds = _config.OwnedSnapshotIds.Where(alive.Contains).ToList() });
        }
        catch (Exception e)
        {
            log.LogError(e, "Pruning failed");
        }
    }
}
