using System.Text.Json.Nodes;
using mk.dev.runner.cli;
using mk.dev.runner.core.Remote;
using mk.dev.runner.desktop;
using mk.helpers;
using Xunit;

namespace mk.dev.runner.tests
{
    public class McpTests
    {
        [Fact]
        public void ToolCallsBecomeCommandWords()
        {
            var (args, changes) = McpTools.Build("start", new JsonObject { ["targets"] = new JsonArray("api", "web"), ["wait"] = true, ["timeout"] = 30, ["project"] = "Shop" });

            Assert.Equal(["start", "--wait", "--timeout", "30", "--project", "Shop", "--json", "--", "api", "web"], args);
            Assert.True(changes);
        }

        [Fact]
        public void ReadActionsAndDryRunsChangeNothing()
        {
            Assert.False(McpTools.Build("service", new JsonObject { ["action"] = "list" }).Changes);
            Assert.False(McpTools.Build("service", new JsonObject { ["action"] = "set", ["service"] = "api", ["port"] = 5000, ["dry_run"] = true }).Changes);
            Assert.True(McpTools.Build("service", new JsonObject { ["action"] = "set", ["service"] = "api", ["port"] = 5000 }).Changes);
            Assert.False(McpTools.Build("logs", null).Changes);
        }

        [Fact]
        public void RemoveSaysYesAndRepeatedOptionsRepeat()
        {
            var (args, _) = McpTools.Build("service", new JsonObject { ["action"] = "remove", ["service"] = "api" });
            Assert.Contains("--yes", args);

            var (add, _) = McpTools.Build("service", new JsonObject { ["action"] = "add", ["service"] = "x", ["type"] = "command", ["arg"] = new JsonArray("a", "b"), ["container_port"] = 80 });
            Assert.Equal(["service", "--type", "command", "--arg", "a", "--arg", "b", "--container-port", "80", "--json", "--", "add", "x"], add);
        }

        [Fact]
        public void UnknownArgumentsAndMissingRequiredOnesAreRefused()
        {
            Assert.Throws<RemoteError>(() => McpTools.Build("status", new JsonObject { ["nope"] = 1 }));
            Assert.Throws<RemoteError>(() => McpTools.Build("runs", null));
        }

        [Fact]
        public void AccessLevels()
        {
            Assert.NotNull(AiAccess.Refusal(AiAccess.Off, changes: false));
            Assert.Null(AiAccess.Refusal(AiAccess.Read, changes: false));
            Assert.NotNull(AiAccess.Refusal(AiAccess.Read, changes: true));
            Assert.Null(AiAccess.Refusal(AiAccess.Full, changes: true));
        }

        [Fact]
        public void UnknownAccessIsReadOnlyAndCaseIsIgnored()
        {
            Assert.NotNull(AiAccess.Refusal("everything", changes: true));
            Assert.Null(AiAccess.Refusal("everything", changes: false));
            Assert.NotNull(AiAccess.Refusal("OFF", changes: false));
            Assert.Null(AiAccess.Refusal(null, changes: true));
        }

        [Fact]
        public void PipeKeepsAnsweringAfterAClientDropsOut()
        {
            var name = "mk.dev.runner.test." + Guid.NewGuid().ToString("N");
            using var server = new RemoteServer(name, req => RemoteReply.Ok(new JsonObject { ["echo"] = req["cmd"].ReadString() }));
            server.Start();
            using (var dropped = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut))
                dropped.Connect(2000);
            var reply = RemotePipe.Send(name, new JsonObject { ["cmd"] = "ping" });
            Assert.Equal("ping", reply["echo"].ReadString());
        }

        [Fact]
        public void AnswersInitializeAndListsToolsWithSchemas()
        {
            var init = Mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""")!;
            Assert.Equal("2025-06-18", init["result"]?["protocolVersion"].ReadString());
            Assert.Null(Mcp.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));

            var tools = (Mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")!["result"]?["tools"] as JsonArray)!;
            var service = tools.OfType<JsonObject>().Single(t => t["name"].ReadString() == "service");
            Assert.Equal("action", service["inputSchema"]?["required"]?[0].ReadString());
            Assert.Equal(-32601, Mcp.Handle("""{"jsonrpc":"2.0","id":3,"method":"nope"}""")!["error"]?["code"].ReadInt());
        }

        [Fact]
        public void ClaudeDesktopEntryIsAddedAndOtherServersKept()
        {
            using var t = new TempProject("{}");
            var path = Path.Combine(t.Dir, "claude_desktop_config.json");
            File.WriteAllText(path, """{ "mcpServers": { "other": { "command": "x" } }, "theme": "dark" }""");

            ClaudeSetup.AddToDesktop(path);

            var config = File.ReadAllText(path).ParseJsonObject();
            Assert.Equal("x", config["mcpServers"]?["other"]?["command"].ReadString());
            Assert.Equal("mcp", config["mcpServers"]?["devrunner"]?["args"]?[0].ReadString());
            Assert.Equal("dark", config["theme"].ReadString());
        }

        [Fact]
        public void ClaudeDesktopConfigWithCommentsIsLeftAlone()
        {
            using var t = new TempProject("{}");
            var path = Path.Combine(t.Dir, "claude_desktop_config.json");
            File.WriteAllText(path, "{ // mine\n }");

            Assert.Throws<InvalidOperationException>(() => ClaudeSetup.AddToDesktop(path));
            Assert.Equal("{ // mine\n }", File.ReadAllText(path));
        }
    }
}
