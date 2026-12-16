using TimeMachine.Core;

namespace TimeMachine.Tests;

public class PathRulesTests
{
    [Theory]
    [InlineData(@"C:\Users\me", @"C:\Users\me\Docs\a.txt", "Docs/a.txt")]
    [InlineData(@"C:\Users\me\", @"c:\users\ME", "")]
    [InlineData(@"C:\Users\me", @"C:/Users/me/x", "x")]
    [InlineData(@"C:\", @"C:\x\y", "x/y")]
    [InlineData(@"C:\Users\me", @"C:\Users\meOther", null)]
    [InlineData(@"C:\Users\me", @"C:\Users\me\..\you", null)]
    [InlineData(@"C:\Users\me", @"D:\Users\me", null)]
    public void Relative(string root, string path, string? rel) => Assert.Equal(rel, PathRules.RelativeTo(root, path));

    [Theory]
    [InlineData(@"c:\x", @"C:\")]
    [InlineData(@"D:", @"D:\")]
    [InlineData(@"\\server\x", null)]
    [InlineData(@"C:x", null)]
    public void Volume(string p, string? v) => Assert.Equal(v, PathRules.VolumeOf(p));

    [Fact]
    public void Parent_and_name()
    {
        Assert.Equal("a/b", PathRules.ParentOf("a/b/c.txt"));
        Assert.Equal("", PathRules.ParentOf("c.txt"));
        Assert.Equal("c.txt", PathRules.NameOf("a/b/c.txt"));
    }
}
