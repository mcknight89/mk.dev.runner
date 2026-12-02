using System.Text;
using System.Text.Json.Nodes;
using mk.dev.runner.core.Config;
using mk.helpers;

namespace mk.dev.runner.core
{
    public sealed class ProjectDefinition
    {
        public string DotnetMode { get; set; } = "watch";
        public string? Solution { get; set; }
        public bool AutoRetry { get; set; }
        public int MaxRetries { get; set; } = 5;
        public bool AutoRebuild { get; set; } = true;
        public List<ServiceDefinition> Services { get; set; } = [];
    }

    public sealed class ServiceDefinition
    {
        public string? OriginalKey { get; set; }
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Dir { get; set; } = ".";
        public string Type { get; set; } = "dotnet";
        public string? Color { get; set; }
        public int? Port { get; set; }
        public bool Enabled { get; set; } = true;
        public string Health { get; set; } = "auto";
        public string? HealthValue { get; set; }
        public string? Cmd { get; set; }
        public string? Args { get; set; }
        public string? Script { get; set; }
        public string? Url { get; set; }
    }

    public sealed partial class Project
    {
        public static readonly string[] ServiceTypes = [.. Enum.GetNames<ServiceType>().Select(n => n.ToLowerInvariant()).OrderBy(n => n == "command")];
        public static readonly string[] DotnetModes = [.. Enum.GetNames<DotnetMode>().Select(n => n.ToLowerInvariant())];
        public static readonly string[] Colors = ["cyan", "green", "magenta", "yellow", "blue", "red", "white", "orange", "teal", "purple", "pink", "lime"];

        public ProjectDefinition ReadDefinition()
        {
            lock (_gate)
            {
                var raw = Json.ReadObject(ConfigPath, missingIsEmpty: false);
                var g = raw["globals"] as JsonObject ?? new JsonObject();
                var def = new ProjectDefinition
                {
                    DotnetMode = (g["dotnetMode"].ReadString() ?? "watch").Trim().ToLowerInvariant(),
                    Solution = g["solution"].ReadString(),
                    AutoRetry = g["autoRetry"].ReadBool() ?? false,
                    MaxRetries = g["maxRetries"].ReadInt() ?? 5,
                    AutoRebuild = g["autoRebuild"].ReadBool() ?? true,
                };
                foreach (var s in (raw["services"] as JsonArray)?.OfType<JsonObject>() ?? [])
                {
                    var key = s["key"].ReadString() ?? "";
                    def.Services.Add(new ServiceDefinition
                    {
                        OriginalKey = key,
                        Key = key,
                        Name = s["name"].ReadString() ?? key,
                        Dir = s["dir"].ReadString() ?? ".",
                        Type = (s["type"].ReadString() ?? "command").ToLowerInvariant(),
                        Color = s["color"].ReadString(),
                        Port = s["defaultPort"].ReadInt(),
                        Enabled = s["enabled"].ReadBool() ?? true,
                        Health = (s["health"]?["type"].ReadString() ?? (s["readyPattern"].ReadString() != null ? "log" : "auto")).ToLowerInvariant(),
                        HealthValue = s["health"]?["path"].ReadString() ?? s["health"]?["pattern"].ReadString() ?? s["readyPattern"].ReadString(),
                        Cmd = s["cmd"].ReadString(),
                        Args = (s["args"] as JsonArray) is { } a ? CommandArgs.Join(a.Select(x => x.ReadString()).OfType<string>()) : null,
                        Script = s["script"].ReadString(),
                        Url = s["url"].ReadString(),
                    });
                }
                return def;
            }
        }

        public static List<string> Validate(ProjectDefinition def)
        {
            var problems = new List<string>();
            if (def.DotnetMode == "managed" && string.IsNullOrWhiteSpace(def.Solution))
                problems.Add("Managed builds need the solution file.");
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in def.Services)
            {
                var label = string.IsNullOrWhiteSpace(s.Name) ? s.Key : s.Name;
                if (string.IsNullOrWhiteSpace(s.Key))
                    problems.Add($"A service has no key.");
                else if (!keys.Add(s.Key.Trim()))
                    problems.Add($"Two services use the key '{s.Key}'.");
                if (string.IsNullOrWhiteSpace(s.Dir))
                    problems.Add($"{label}: no folder.");
                if (s.Type == "command" && string.IsNullOrWhiteSpace(s.Cmd))
                    problems.Add($"{label}: no command to run.");
                if (s.Port is < 1 or > 65535)
                    problems.Add($"{label}: the port must be 1–65535.");
            }
            return problems;
        }

        public void SaveDefinition(ProjectDefinition def)
        {
            lock (_gate)
            {
                var problems = Validate(def);
                if (problems.Count > 0)
                    throw new InvalidOperationException(string.Join("\n", problems));

                var raw = Json.ReadObject(ConfigPath, missingIsEmpty: false);
                var g = raw.GetOrCreateObject("globals");
                g["dotnetMode"] = def.DotnetMode;
                Set(g, "solution", def.Solution);
                g["autoRetry"] = def.AutoRetry;
                if (def.AutoRetry || g["maxRetries"] != null)
                    g["maxRetries"] = def.MaxRetries;
                if (!def.AutoRebuild || g["autoRebuild"] != null)
                    g["autoRebuild"] = def.AutoRebuild;

                var old = (raw["services"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
                var services = new JsonArray();
                foreach (var s in def.Services)
                {
                    var node = s.OriginalKey == null ? null
                        : old.FirstOrDefault(o => string.Equals(o["key"].ReadString(), s.OriginalKey, StringComparison.OrdinalIgnoreCase));
                    var o = node != null ? (JsonObject)node.DeepClone() : new JsonObject();
                    o["key"] = s.Key.Trim();
                    o["name"] = string.IsNullOrWhiteSpace(s.Name) ? s.Key.Trim() : s.Name.Trim();
                    o["dir"] = s.Dir.Trim();
                    o["type"] = s.Type;
                    Set(o, "color", s.Color);
                    if (s.Port is { } port)
                        o["defaultPort"] = port;
                    else
                        o.Remove("defaultPort");
                    o["enabled"] = s.Enabled;
                    o.Remove("readyPattern");
                    var value = string.IsNullOrWhiteSpace(s.HealthValue) ? null : s.HealthValue.Trim();
                    if (s.Health == "auto")
                        o.Remove("health");
                    else
                    {
                        var health = o["health"] as JsonObject ?? new JsonObject();
                        health["type"] = s.Health;
                        health.Remove("path");
                        health.Remove("pattern");
                        if (value != null && s.Health == "http")
                            health["path"] = value;
                        if (value != null && s.Health == "log")
                            health["pattern"] = value;
                        o["health"] = health;
                    }
                    Set(o, "url", s.Url);
                    Set(o, "cmd", s.Type == "command" ? s.Cmd : null);
                    Set(o, "script", s.Type == "npm" ? s.Script : null);
                    var args = CommandArgs.Split(s.Args);
                    if (args.Count > 0)
                        o["args"] = new JsonArray(args.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
                    else
                        o.Remove("args");
                    services.Add(o);

                    if (s.OriginalKey != null && !s.OriginalKey.Equals(s.Key.Trim(), StringComparison.OrdinalIgnoreCase))
                        RenameLocalService(s.OriginalKey, s.Key.Trim());
                }
                raw["services"] = services;
                Json.WriteObject(ConfigPath, raw);
                Reload();
            }
        }

        private void RenameLocalService(string from, string to)
        {
            if (_local["services"] is not JsonObject svcs || svcs[from] is not JsonObject mine)
                return;
            svcs.Remove(from);
            svcs[to] = mine;
            SaveLocal();
        }

        private static void Set(JsonObject o, string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                o.Remove(key);
            else
                o[key] = value.Trim();
        }
    }
}
