using System.Management;
using TimeMachine.Core;

namespace TimeMachine.Service;

/// <summary>VSS through WMI (root\cimv2: Win32_ShadowCopy, Win32_ShadowStorage, Win32_Volume).</summary>
public sealed class WmiSnapshotSource(ILogger<WmiSnapshotSource> log) : ISnapshotSource
{
    private static readonly ManagementScope Scope = new(@"\\.\root\cimv2");

    public IReadOnlyList<Snapshot> List()
    {
        var letters = VolumeLetters();
        var list = new List<Snapshot>();
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery("SELECT ID, VolumeName, DeviceObject, InstallDate FROM Win32_ShadowCopy"));
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                var volumeGuidPath = mo["VolumeName"] as string ?? "";
                if (!letters.TryGetValue(volumeGuidPath, out var letter)) continue; // volumes without a drive letter are not browsable
                var created = ManagementDateTimeConverter.ToDateTime((string)mo["InstallDate"]).ToUniversalTime();
                list.Add(new Snapshot((string)mo["ID"], letter, (string)mo["DeviceObject"], created, Owned: false));
            }
        }
        list.Sort((a, b) => a.CreatedUtc.CompareTo(b.CreatedUtc));
        return list;
    }

    public string Create(string volume)
    {
        using var cls = new ManagementClass(Scope, new ManagementPath("Win32_ShadowCopy"), null);
        using var args = cls.GetMethodParameters("Create");
        args["Volume"] = volume;
        args["Context"] = "ClientAccessible";
        using var result = cls.InvokeMethod("Create", args, null);
        var code = Convert.ToUInt32(result["ReturnValue"]);
        if (code != 0) throw new InvalidOperationException(CreateError(code));
        var id = (string)result["ShadowID"];
        log.LogInformation("Snapshot {Id} taken of {Volume}", id, volume);
        return id;
    }

    public void Delete(string shadowId)
    {
        if (!Guid.TryParse(shadowId.Trim('{', '}'), out var g)) throw new ArgumentException("Not a shadow id", nameof(shadowId));
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery($"SELECT * FROM Win32_ShadowCopy WHERE ID = '{{{g}}}'"));
        foreach (ManagementObject mo in searcher.Get())
            using (mo) mo.Delete();
        log.LogInformation("Snapshot {Id} deleted", shadowId);
    }

    public void EnsureStorage(string volume, int maxPercent)
    {
        var guidPath = VolumeLetters().FirstOrDefault(kv => string.Equals(kv.Value, volume, StringComparison.OrdinalIgnoreCase)).Key
            ?? throw new InvalidOperationException($"{volume} is not a local volume.");
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery("SELECT * FROM Win32_ShadowStorage"));
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                using var vol = new ManagementObject((string)mo["Volume"]);
                if (!string.Equals(vol["DeviceID"] as string, guidPath, StringComparison.OrdinalIgnoreCase)) continue;
                // Storage exists: just make sure it is big enough.
                var capacity = Convert.ToUInt64(vol["Capacity"]);
                var want = capacity / 100 * (ulong)maxPercent;
                if (Convert.ToUInt64(mo["MaxSpace"]) < want) { mo["MaxSpace"] = want; mo.Put(); }
                return;
            }
        }
        using var cls = new ManagementClass(Scope, new ManagementPath("Win32_ShadowStorage"), null);
        using var args = cls.GetMethodParameters("Create");
        args["Volume"] = volume;
        args["DiffVolume"] = volume;
        args["MaxSpace"] = VolumeCapacity(guidPath) / 100 * (ulong)maxPercent;
        using var result = cls.InvokeMethod("Create", args, null);
        var code = Convert.ToUInt32(result["ReturnValue"]);
        if (code != 0) throw new InvalidOperationException($"Could not set up snapshot storage on {volume} (VSS error {code}).");
    }

    /// <summary>"\\?\Volume{guid}\" → "C:\" for every volume that has a drive letter.</summary>
    private static Dictionary<string, string> VolumeLetters()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery("SELECT DeviceID, DriveLetter FROM Win32_Volume WHERE DriveLetter IS NOT NULL"));
        foreach (ManagementObject mo in searcher.Get())
            using (mo) map[(string)mo["DeviceID"]] = ((string)mo["DriveLetter"]).ToUpperInvariant() + "\\";
        return map;
    }

    private static ulong VolumeCapacity(string guidPath)
    {
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery($"SELECT Capacity FROM Win32_Volume WHERE DeviceID = '{guidPath.Replace(@"\", @"\\")}'"));
        foreach (ManagementObject mo in searcher.Get()) using (mo) return Convert.ToUInt64(mo["Capacity"]);
        return 0;
    }

    private static string CreateError(uint code) => code switch
    {
        1 => "Access denied while taking a snapshot.",
        3 => "Not enough storage to take a snapshot.",
        5 => "Snapshots are not supported on this drive (it must be NTFS).",
        8 => "Windows is busy with another snapshot. Try again in a minute.",
        10 => "Shadow storage is full or not set up. Turn protection on for this drive again.",
        12 => "This drive has reached the limit of 64 snapshots.",
        _ => $"Taking the snapshot failed (VSS error {code}).",
    };
}
