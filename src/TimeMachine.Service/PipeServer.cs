using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using TimeMachine.Core;

namespace TimeMachine.Service;

/// <summary>Answers the app: one JSON request per line, one JSON response per line. Local, signed-in users only.</summary>
public sealed class PipeServer(SnapshotScheduler scheduler, ILogger<PipeServer> log) : BackgroundService
{
    private const int MaxLine = 4096;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var pipe = NamedPipeServerStreamAcl.Create(Protocol.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, Security());
            try
            {
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { await pipe.DisposeAsync(); break; }
            _ = Task.Run(() => Serve(pipe, stop), stop);
        }
    }

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken stop)
    {
        await using (pipe)
        {
            try
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                while (!stop.IsCancellationRequested && pipe.IsConnected)
                {
                    var line = await reader.ReadLineAsync(stop).ConfigureAwait(false);
                    if (line is null) break;
                    var response = line.Length > MaxLine ? new Response(false, "Request too long.") : Handle(Protocol.ReadRequest(line));
                    await writer.WriteLineAsync(Protocol.Write(response)).ConfigureAwait(false);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException) { }
            catch (Exception e) { log.LogError(e, "Pipe client failed"); }
        }
    }

    private Response Handle(Request? r) => r?.Command switch
    {
        null => new Response(false, "Unknown request."),
        Command.Status => new Response(true, Status: scheduler.Status()),
        Command.ListSnapshots => new Response(true, Snapshots: scheduler.ListSnapshots()),
        Command.SnapshotNow => scheduler.SnapshotNow(r.Volume),
        Command.Protect => scheduler.Protect(r.Volume, on: true),
        Command.Unprotect => scheduler.Protect(r.Volume, on: false),
        Command.FreeUp => scheduler.FreeUp(r.Volume, r.KeepAfterUtc),
        Command.SetExclusions => scheduler.SetExclusions(r.Folders, r.UseDefaultExclusions),
        _ => new Response(false, "Unknown request."),
    };

    /// <summary>Interactive users may talk to the pipe; network logons may not.</summary>
    private static PipeSecurity Security()
    {
        var s = new PipeSecurity();
        s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return s;
    }
}
