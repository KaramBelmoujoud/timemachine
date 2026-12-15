using TimeMachine.Core;

namespace TimeMachine.Tests;

public class ProtocolTests
{
    [Fact]
    public void Requests_round_trip_on_one_line()
    {
        var line = Protocol.Write(new Request(Command.SnapshotNow, @"C:\"));
        Assert.DoesNotContain('\n', line);
        Assert.Contains("\"SnapshotNow\"", line);
        Assert.Equal(new Request(Command.SnapshotNow, @"C:\"), Protocol.ReadRequest(line));
    }

    [Fact]
    public void Responses_round_trip()
    {
        var snap = new Snapshot("{a}", @"C:\", "dev", new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc), true);
        var back = Protocol.ReadResponse(Protocol.Write(new Response(true, Snapshots: [snap])));
        Assert.NotNull(back);
        Assert.True(back.Ok);
        Assert.Equal(snap, Assert.Single(back.Snapshots!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"Command\":\"FormatDisk\"}")]
    public void Garbage_reads_as_null(string line) => Assert.Null(Protocol.ReadRequest(line));

    [Fact]
    public void Config_round_trips_and_survives_corruption()
    {
        var dir = Directory.CreateTempSubdirectory("tm-test-");
        try
        {
            var path = Path.Combine(dir.FullName, "config.json");
            new ServiceConfig { ProtectedVolumes = [@"C:\"], IntervalMinutes = 30, OwnedSnapshotIds = ["{x}"] }.Save(path);
            var back = ServiceConfig.Load(path);
            Assert.Equal([@"C:\"], back.ProtectedVolumes);
            Assert.Equal(TimeSpan.FromMinutes(30), back.Interval);
            File.WriteAllText(path, "{ broken");
            Assert.Empty(ServiceConfig.Load(path).ProtectedVolumes);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Interval_is_clamped()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), new ServiceConfig { IntervalMinutes = 1 }.Interval);
        Assert.Equal(TimeSpan.FromDays(1), new ServiceConfig { IntervalMinutes = 99999 }.Interval);
    }
}
