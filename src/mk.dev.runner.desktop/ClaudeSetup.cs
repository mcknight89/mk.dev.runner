using System.Text.Json;
using System.Text.Json.Nodes;
using mk.helpers;

namespace mk.dev.runner.desktop
{
    // Connects Claude to "devrunner mcp": an entry in Claude Desktop's config, or the command for Claude Code.
    internal static class ClaudeSetup
    {
        public static string ServerName => App.IsDev ? "devrunner-dev" : "devrunner";

        public static string Exe => Path.Combine(AppContext.BaseDirectory, "devrunner.exe");

        public static string ClaudeCodeCommand => $"claude mcp add {ServerName} --scope user -- \"{Exe}\" mcp";

        // The Microsoft Store version keeps its files under Packages; the other one in AppData\Roaming.
        public static string? DesktopConfigPath()
        {
            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            var store = Directory.Exists(packages)
                ? Directory.GetDirectories(packages, "Claude_*").Select(d => Path.Combine(d, "LocalCache", "Roaming", "Claude")).FirstOrDefault(Directory.Exists)
                : null;
            var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude");
            var dir = store ?? (Directory.Exists(roaming) ? roaming : null);
            return dir == null ? null : Path.Combine(dir, "claude_desktop_config.json");
        }

        // Adds or updates Dev Runner's entry and leaves everything else as it was.
        public static void AddToDesktop(string configPath)
        {
            var text = File.Exists(configPath) ? File.ReadAllText(configPath) : "";
            if (text.HasJsonComments())
                throw new InvalidOperationException($"{configPath} has comments, which saving would drop. Add Dev Runner by hand: command \"{Exe}\", args [\"mcp\"].");
            JsonObject config;
            try
            {
                config = text.ParseJsonObject();
            }
            catch (JsonException e)
            {
                throw new InvalidOperationException($"{configPath} isn't valid JSON ({e.Message}), so it was left alone.");
            }
            config.GetOrCreateObject("mcpServers")[ServerName] = new JsonObject
            {
                ["command"] = Exe,
                ["args"] = new JsonArray("mcp"),
            };
            FileHelper.WriteAllTextAtomic(configPath, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
        }
    }
}
