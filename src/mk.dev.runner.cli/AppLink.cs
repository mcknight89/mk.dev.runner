using System.Diagnostics;
using System.Text.Json.Nodes;
using mk.dev.runner.core.Remote;

namespace mk.dev.runner.cli
{
    // Talks to the running Dev Runner app, starting it in the tray when it isn't open.
    internal static class AppLink
    {
        public const string AppExe = "DevRunner.Desktop.exe";

        // The installed copy sits next to Velopack's Update.exe; any other copy is a DEV build with its own settings.
        public static bool IsDev => !File.Exists(Path.Combine(AppContext.BaseDirectory, "..", "Update.exe"));

        private static string Pipe => RemotePipe.Name(IsDev);

        // "ai" when the MCP server sends; the app checks it against its AI access setting.
        public static string? Via { get; set; }

        public static JsonObject Send(JsonObject request)
        {
            return TrySend(request) ?? StartAndSend(request);
        }

        // Null when the app isn't running.
        public static JsonObject? TrySend(JsonObject request)
        {
            if (Via != null)
                request["via"] = Via;
            try
            {
                return RemoteReply.Check(RemotePipe.Send(Pipe, request, connectMs: 500));
            }
            catch (TimeoutException)
            {
                return null;
            }
        }

        private static JsonObject StartAndSend(JsonObject request)
        {
            Start();
            return RemoteReply.Check(RemotePipe.Send(Pipe, request));
        }

        public static void Start()
        {
            var exe = Path.Combine(AppContext.BaseDirectory, AppExe);
            if (!File.Exists(exe))
                throw new RemoteError(ExitCodes.NoApp, $"Dev Runner isn't running, and {AppExe} isn't next to this command to start it.");
            Output.Note("Starting Dev Runner…");
            Process.Start(new ProcessStartInfo(exe, "--background") { UseShellExecute = false })?.Dispose();
            var until = DateTime.Now.AddSeconds(30);
            while (DateTime.Now < until)
            {
                if (TrySend(new JsonObject { ["cmd"] = "ping" }) != null)
                    return;
                Thread.Sleep(250);
            }
            throw new RemoteError(ExitCodes.NoApp, "Dev Runner didn't start within 30 seconds.");
        }

        // Tells the app a project's files changed, if it's running and has the project. Returns a problem, or null.
        public static string? Notify(string command, string configPath)
        {
            try
            {
                TrySend(new JsonObject { ["cmd"] = command, ["project"] = configPath });
                return null;
            }
            catch (RemoteError e) when (e.Code == ExitCodes.NotFound)
            {
                return null;
            }
            catch (RemoteError e)
            {
                return e.Message;
            }
        }
    }
}
