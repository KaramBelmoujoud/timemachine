namespace TimeMachine.Core;

/// <summary>Lists one folder level. Returns null when the folder does not exist or cannot be read.</summary>
public interface IFolderReader
{
    IReadOnlyList<FolderEntry>? List(string folderPath);
}

public sealed class FileSystemFolderReader : IFolderReader
{
    public IReadOnlyList<FolderEntry>? List(string folderPath)
    {
        try
        {
            var dir = new DirectoryInfo(folderPath);
            if (!dir.Exists) return null;
            var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System, RecurseSubdirectories = false };
            var list = new List<FolderEntry>();
            foreach (var i in dir.EnumerateFileSystemInfos("*", opts))
            {
                var isDir = (i.Attributes & FileAttributes.Directory) != 0;
                list.Add(new FolderEntry(i.Name, isDir, isDir ? 0 : ((FileInfo)i).Length, i.LastWriteTimeUtc));
            }
            return list;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }
}
