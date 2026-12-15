using TimeMachine.Core;

namespace TimeMachine.Tests;

public class SnapshotPathsTests
{
    private static readonly Snapshot Snap = new("{1}", @"C:\", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7", DateTime.UtcNow, true);

    [Theory]
    [InlineData(@"C:\Users\me\Documents", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7\Users\me\Documents")]
    [InlineData(@"c:\users\me\a.txt", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7\users\me\a.txt")]
    [InlineData(@"C:\Users\me\", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7\Users\me")]
    [InlineData(@"C:/Users/me", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7\Users\me")]
    [InlineData(@"C:\", @"\\?\GLOBALROOT\Device\HarddiskVolumeShadowCopy7\")]
    public void Maps_paths_on_the_volume(string live, string expected) => Assert.Equal(expected, SnapshotPaths.Map(Snap, live));

    [Theory]
    [InlineData(@"D:\Users\me")]
    [InlineData(@"C:\Users\..\Windows")]
    [InlineData(@"C:\Users\.\me")]
    [InlineData(@"\\server\share\x")]
    [InlineData(@"\\?\C:\Users")]
    [InlineData(@"C:\a\\b")]
    [InlineData(@"C:\a\b:stream")]
    [InlineData(@"Cx\a")]
    [InlineData("")]
    public void Rejects_paths_off_the_volume_or_with_tricks(string live) => Assert.Null(SnapshotPaths.Map(Snap, live));

    [Theory]
    [InlineData(@"c:\x", @"C:\")]
    [InlineData(@"D:", @"D:\")]
    [InlineData(@"\\server\x", null)]
    [InlineData(@"1:\x", null)]
    [InlineData(@"C:x", null)]
    public void Finds_the_volume(string live, string? expected) => Assert.Equal(expected, SnapshotPaths.VolumeOf(live));
}
