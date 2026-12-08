using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // "devrunner mcp": an MCP server over stdin/stdout (one JSON-RPC message per line) for AI assistants.
    // Each tool runs the matching devrunner command; Dev Runner's AI access setting decides what's allowed.
    internal static class Mcp
    {
        private const string Version = "2025-06-18";

        private const string Instructions = """
            Dev Runner runs a project's services (dotnet, npm, docker, compose, commands) from its .dev.json.
            Start with status to see what's running, logs with errors=true to see why something failed, and
            start/restart with wait=true to know when it's up. Targets are service keys, names, sections or 'all'.
            Tools that change .dev.json take dry_run=true to show the change first.
            """;

        public static int Run(CliArgs a)
        {
            a.Allow("mcp");
            a.NoMoreWords("mcp");
            AppLink.Via = "ai";
            using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            while (input.ReadLine() is { } line)
            {
                if (line.Trim().Length == 0)
                    continue;
                var reply = Handle(line);
                if (reply != null)
                    output.WriteLine(reply.ToJsonString(Output.OneLine));
            }
            return ExitCodes.Ok;
        }

        // Null for notifications, which get no reply.
        public static JsonObject? Handle(string line)
        {
            JsonObject message;
            try
            {
                message = line.ParseJsonObject();
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                return Error(null, -32700, "Not a JSON object.");
            }
            var id = message["id"]?.DeepClone();
            var method = message["method"].ReadString();
            if (id == null)
                return null;
            try
            {
                return method switch
                {
                    "initialize" => Result(id, new JsonObject
                    {
                        ["protocolVersion"] = message["params"]?["protocolVersion"].ReadString() ?? Version,
                        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                        ["serverInfo"] = new JsonObject { ["name"] = "devrunner", ["version"] = typeof(Mcp).Assembly.GetName().Version?.ToString(3) },
                        ["instructions"] = Instructions,
                    }),
                    "ping" => Result(id, new JsonObject()),
                    "tools/list" => Result(id, new JsonObject { ["tools"] = McpTools.List() }),
                    "tools/call" => Result(id, Call(message["params"] as JsonObject)),
                    _ => Error(id, -32601, $"Unknown method {method}."),
                };
            }
            catch (RemoteError e)
            {
                return Error(id, -32602, e.Message);
            }
            catch (Exception e)
            {
                return Error(id, -32603, e.Message);
            }
        }

        private static JsonObject Call(JsonObject? p)
        {
            var name = p?["name"].ReadString() ?? throw new RemoteError(ExitCodes.Usage, "No tool name.");
            var (args, changes) = McpTools.Build(name, p?["arguments"] as JsonObject);
            if (Refusal(changes) is { } refused)
                return Content(refused, isError: true);
            var (code, text) = Capture(args);
            return Content(text.Length > 0 ? text : code == ExitCodes.Ok ? "Nothing to show." : $"Failed with exit code {code}.", code != ExitCodes.Ok);
        }

        // What Dev Runner's AI access setting says about this call, or null when it's allowed.
        private static string? Refusal(bool changes)
        {
            var access = AppLink.Send(new JsonObject { ["cmd"] = "ping" })["aiAccess"].ReadString();
            return AiAccess.Refusal(access, changes);
        }

        // Runs the command with its output and messages collected instead of written to the console.
        private static (int Code, string Text) Capture(List<string> args)
        {
            var oldOut = Console.Out;
            var oldError = Console.Error;
            var text = new StringWriter();
            Console.SetOut(text);
            Console.SetError(text);
            try
            {
                var code = Program.Execute([.. args]);
                return (code, text.ToString().Trim());
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldError);
            }
        }

        private static JsonObject Content(string text, bool isError)
        {
            return new JsonObject
            {
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
                ["isError"] = isError,
            };
        }

        private static JsonObject Result(JsonNode id, JsonObject result)
        {
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }

        private static JsonObject Error(JsonNode? id, int code, string message)
        {
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
        }
    }
}
