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

    /// <summary>
    /// Windows 11 and 10 have no API for creating shadow storage directly (Win32_ShadowStorage.Create is Server-only).
    /// Turning on System Protection for the drive creates it, the same as the System Properties dialog does;
    /// "vssadmin resize shadowstorage" (supported on client Windows) then sets the cap.
    /// </summary>
    public void EnsureStorage(string volume, int maxPercent)
    {
        if (!HasStorage(volume))
        {
            // Best effort: some PCs refuse this (policy, or the call is made from inside a package). Taking a snapshot
            // creates the storage area on client Windows anyway, so a refusal here is logged, not fatal.
            try
            {
                using var sr = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null);
                using var args = sr.GetMethodParameters("Enable");
                args["Drive"] = volume;
                using var result = sr.InvokeMethod("Enable", args, null);
                var code = Convert.ToUInt32(result["ReturnValue"]);
                if (code == 0) log.LogInformation("System Protection turned on for {Volume}", volume);
                else log.LogWarning("SystemRestore.Enable({Volume}) returned 0x{Code:X}; continuing without it", volume, code);
            }
            catch (ManagementException e)
            {
                log.LogWarning(e, "SystemRestore.Enable({Volume}) failed; continuing without it", volume);
            }
        }
        var drive = volume.TrimEnd('\\');
        var (exit, output) = Run("vssadmin.exe", $"resize shadowstorage /For={drive} /On={drive} /MaxSize={maxPercent}%");
        if (exit != 0) log.LogWarning("vssadmin resize for {Volume} exited {Code}: {Output}", volume, exit, output.Trim());
        // On client Windows the storage area may only appear with the first snapshot; the scheduler calls this again after taking it.
        if (!HasStorage(volume)) log.LogInformation("No shadow storage on {Volume} yet; it is created with the first snapshot", volume);
    }

    public IReadOnlyList<VolumeStorage> Storage()
    {
        var letters = VolumeLetters();
        var list = new List<VolumeStorage>();
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery("SELECT Volume, UsedSpace, MaxSpace FROM Win32_ShadowStorage"));
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                var reference = (mo["Volume"] as string ?? "").Replace(@"\\", @"\");
                var match = letters.FirstOrDefault(kv => reference.Contains(kv.Key, StringComparison.OrdinalIgnoreCase));
                if (match.Value is null) continue;
                list.Add(new VolumeStorage(match.Value, (long)Convert.ToUInt64(mo["UsedSpace"]), (long)Convert.ToUInt64(mo["MaxSpace"])));
            }
        }
        return list;
    }

    private static bool HasStorage(string volume)
    {
        var guidPath = VolumeLetters().FirstOrDefault(kv => string.Equals(kv.Value, volume, StringComparison.OrdinalIgnoreCase)).Key
            ?? throw new InvalidOperationException($"{volume} is not a local volume.");
        using var searcher = new ManagementObjectSearcher(Scope, new ObjectQuery("SELECT Volume FROM Win32_ShadowStorage"));
        foreach (ManagementObject mo in searcher.Get())
        {
            using (mo)
            {
                // Volume is a reference such as Win32_Volume.DeviceID="\\\\?\\Volume{guid}\\"
                var reference = (mo["Volume"] as string ?? "").Replace(@"\\", @"\");
                if (reference.Contains(guidPath, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    private static (int Exit, string Output) Run(string exe, string arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), arguments)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(30_000);
        return (p.HasExited ? p.ExitCode : -1, output);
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
