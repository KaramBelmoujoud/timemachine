using TimeMachine.Core;

namespace TimeMachine.Tests;

public class FolderReaderTests
{
    [Fact]
    public void Lists_one_level()
    {
        var dir = Directory.CreateTempSubdirectory("tm-test-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "a.txt"), "hello");
            Directory.CreateDirectory(Path.Combine(dir.FullName, "sub"));
            File.WriteAllText(Path.Combine(dir.FullName, "sub", "deep.txt"), "x");
            var list = new FileSystemFolderReader().List(dir.FullName)!;
            Assert.Equal(2, list.Count);
            Assert.Equal(5, list.Single(e => e.Name == "a.txt").Size);
            Assert.True(list.Single(e => e.Name == "sub").IsDirectory);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Missing_folder_is_null() => Assert.Null(new FileSystemFolderReader().List(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())));
}
