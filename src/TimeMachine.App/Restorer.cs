using System.IO;
using TimeMachine.Core;

namespace TimeMachine.App;

/// <summary>Copies files and folders out of a snapshot. Never overwrites: a taken name gets a "(restored …)" suffix.</summary>
public static class Restorer
{
    /// <returns>The path the item was restored to.</returns>
    public static string Restore(string sourceInSnapshot, string targetPath, bool isDirectory, DateTime snapshotLocal)
    {
        var target = RestorePlanner.ChooseTarget(isDirectory ? targetPath.TrimEnd('\\') + "\\" : targetPath, snapshotLocal,
            p => File.Exists(p.TrimEnd('\\')) || Directory.Exists(p.TrimEnd('\\'))).TrimEnd('\\');
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (isDirectory) CopyFolder(sourceInSnapshot, target);
        else CopyFile(sourceInSnapshot, target);
        return target;
    }

    private static void CopyFile(string from, string to)
    {
        File.Copy(from, to, overwrite: false);
        File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from));
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint };
        foreach (var f in Directory.EnumerateFiles(from, "*", opts)) CopyFile(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.EnumerateDirectories(from, "*", opts)) CopyFolder(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
