using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using mk.helpers;

namespace mk.dev.runner.core.Remote
{
    // one JSON request line, one JSON reply line, over a pipe only this user can open
    public static class RemotePipe
    {
        public static string Name(bool dev)
        {
            return $"mk.dev.runner.{Environment.UserName.ToLowerInvariant()}" + (dev ? ".dev" : "");
        }

        public static JsonObject Send(string pipeName, JsonObject request, int connectMs = 2000, int replyMs = 180_000)
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(connectMs);
            WriteLine(pipe, request);
            var reply = ReadLine(pipe, replyMs) ?? throw new RemoteError(ExitCodes.Failed, "Dev Runner closed the connection without answering.");
            return reply.ParseJsonObject();
        }

        internal static void WriteLine(Stream pipe, JsonObject message)
        {
            var bytes = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
            pipe.Write(bytes);
            pipe.Flush();
        }

        internal static string? ReadLine(Stream pipe, int timeoutMs)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
            try
            {
                return reader.ReadLineAsync(cts.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                throw new RemoteError(ExitCodes.Failed, "Dev Runner didn't answer in time.");
            }
        }
    }
}
