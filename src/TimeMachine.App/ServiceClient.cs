using System.IO;
using System.IO.Pipes;
using System.Text;
using TimeMachine.Core;

namespace TimeMachine.App;

/// <summary>Talks to TimeMachine.Service over its named pipe. One short connection per request.</summary>
public static class ServiceClient
{
    public static async Task<Response> SendAsync(Request request, CancellationToken ct = default)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", Protocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(2000, ct);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            await writer.WriteLineAsync(Protocol.Write(request));
            var line = await reader.ReadLineAsync(ct);
            return (line is null ? null : Protocol.ReadResponse(line)) ?? new Response(false, "The Time Machine service sent an unreadable answer.");
        }
        catch (TimeoutException)
        {
            return new Response(false, "The Time Machine service isn't running.");
        }
        catch (IOException e)
        {
            return new Response(false, "Couldn't reach the Time Machine service: " + e.Message);
        }
        catch (UnauthorizedAccessException)
        {
            return new Response(false, "Windows refused access to the Time Machine service.");
        }
    }
}
