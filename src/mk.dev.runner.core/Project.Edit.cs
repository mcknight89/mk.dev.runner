using System.Text;
using System.Text.Json;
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
        public string? Group { get; set; }
        public int? Port { get; set; }
        public bool Enabled { get; set; } = true;
        public string Health { get; set; } = "auto";
        public string? HealthValue { get; set; }
        public string? Cmd { get; set; }
        public string? Args { get; set; }
        public string? Script { get; set; }
        public string? Url { get; set; }
        public string? Image { get; set; }
        public int? ContainerPort { get; set; }
        public string? DockerArgs { get; set; }
        public string? ComposeFile { get; set; }
        public string? ComposeService { get; set; }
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
                return DefinitionFrom(Json.ReadObject(ConfigPath, missingIsEmpty: false));
            }
        }

        public JsonObject ReadConfigJson()
        {
            lock (_gate)
            {
                return Json.ReadObject(ConfigPath, missingIsEmpty: false);
            }
        }

        // Saves the whole config as given, once it reads and passes the same checks as the editor.
        public void SaveConfigJson(JsonObject raw)
        {
            lock (_gate)
            {
                try
                {
                    raw.Deserialize<ProjectConfig>(Json.Options);
                }
                catch (JsonException e)
                {
                    throw new InvalidOperationException($"{(string.IsNullOrEmpty(e.Path) ? "" : e.Path.TrimStart('$', '.') + ": ")}not the right kind of value.");
                }
                var problems = Validate(DefinitionFrom(raw));
                if (problems.Count > 0)
                    throw new InvalidOperationException(string.Join("\n", problems));
                Json.WriteObject(ConfigPath, raw);
                Reload();
            }
        }

        private static ProjectDefinition DefinitionFrom(JsonObject raw)
        {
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
                    Group = s["group"].ReadString(),
                    Port = s["defaultPort"].ReadInt(),
                    Enabled = s["enabled"].ReadBool() ?? true,
                    Health = (s["health"]?["type"].ReadString() ?? (s["readyPattern"].ReadString() != null ? "log" : "auto")).ToLowerInvariant(),
                    HealthValue = s["health"]?["path"].ReadString() ?? s["health"]?["pattern"].ReadString() ?? s["readyPattern"].ReadString(),
                    Cmd = s["cmd"].ReadString(),
                    Args = (s["args"] as JsonArray) is { } a ? CommandArgs.Join(a.Select(x => x.ReadString()).OfType<string>()) : null,
                    Script = s["script"].ReadString(),
                    Url = s["url"].ReadString(),
                    Image = s["image"].ReadString(),
                    ContainerPort = s["containerPort"].ReadInt(),
                    DockerArgs = (s["dockerArgs"] as JsonArray) is { } da ? CommandArgs.Join(da.Select(x => x.ReadString()).OfType<string>()) : null,
                    ComposeFile = s["composeFile"].ReadString(),
                    ComposeService = s["composeService"].ReadString(),
                });
            }
            return def;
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
                if (s.Type == "docker" && string.IsNullOrWhiteSpace(s.Image))
                    problems.Add($"{label}: no image to run.");
                if (s.ContainerPort is < 1 or > 65535)
                    problems.Add($"{label}: the container port must be 1–65535.");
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
                if (def.AutoRetry || g["autoRetry"] != null)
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
                    Set(o, "group", s.Group);
                    if (s.Port is { } port)
                        o["defaultPort"] = port;
                    else
                        o.Remove("defaultPort");
                    if (!s.Enabled || o["enabled"] != null)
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
                    var docker = s.Type == "docker";
                    var compose = s.Type == "compose";
                    Set(o, "image", docker ? s.Image : null);
                    if (docker && s.ContainerPort is { } cport)
                        o["containerPort"] = cport;
                    else
                        o.Remove("containerPort");
                    var dockerArgs = docker ? CommandArgs.Split(s.DockerArgs) : [];
                    if (dockerArgs.Count > 0)
                        o["dockerArgs"] = new JsonArray(dockerArgs.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
                    else
                        o.Remove("dockerArgs");
                    Set(o, "composeFile", compose ? s.ComposeFile : null);
                    Set(o, "composeService", compose ? s.ComposeService : null);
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

        // Saves the sections (in order) and each service's section and position, as arranged in the main window.
        public void SaveLayout(IReadOnlyList<string> sections, IReadOnlyList<(string Key, string Group)> services)
        {
            lock (_gate)
            {
                var raw = Json.ReadObject(ConfigPath, missingIsEmpty: false);
                var old = (raw["services"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
                var ordered = new JsonArray();
                foreach (var (key, group) in services)
                {
                    var node = old.FirstOrDefault(o => string.Equals(o["key"].ReadString(), key, StringComparison.OrdinalIgnoreCase));
                    if (node == null)
                        continue;
                    old.Remove(node);
                    var o = (JsonObject)node.DeepClone();
                    Set(o, "group", group);
                    ordered.Add(o);
                }
                foreach (var rest in old)
                    ordered.Add(rest.DeepClone());
                raw["services"] = ordered;
                var names = sections.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (names.Count > 0)
                    raw["sections"] = new JsonArray(names.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
                else
                    raw.Remove("sections");
                Json.WriteObject(ConfigPath, raw);
                Reload();
            }
        }

        public void RemoveService(string key)
        {
            lock (_gate)
            {
                var raw = Json.ReadObject(ConfigPath, missingIsEmpty: false);
                if (raw["services"] is JsonArray arr
                    && arr.OfType<JsonObject>().FirstOrDefault(o => string.Equals(o["key"].ReadString(), key, StringComparison.OrdinalIgnoreCase)) is { } node)
                {
                    arr.Remove(node);
                    Json.WriteObject(ConfigPath, raw);
                }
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
