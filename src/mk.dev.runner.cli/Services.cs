using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Config;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // service list|show|add|set|rename|move|remove: changes services in .dev.json
    internal static class Services
    {
        public static readonly string[] Subs = ["list", "show", "add", "set", "rename", "move", "remove"];

        private static readonly string[] Fields =
        [
            "name", "dir", "port", "url", "section", "color", "script", "cmd", "arg", "env", "health", "image",
            "container-port", "docker-arg", "compose-file", "compose-service", "disabled", "enabled",
        ];

        private static readonly string[] Unsettable =
        [
            "name", "url", "port", "color", "section", "script", "cmd", "arg", "env", "health", "image",
            "container-port", "docker-arg", "compose-file", "compose-service",
        ];

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "service", Subs) switch
            {
                "list" => List(a),
                "show" => Show(a),
                "add" => Add(a),
                "set" => Set(a),
                "rename" => Rename(a),
                "move" => Move(a),
                _ => Remove(a),
            };
        }

        private static int List(CliArgs a)
        {
            a.Allow("service list");
            a.NoMoreWords("service list");
            var p = ProjectRef.Load(a);
            var rows = p.Config.Services.Select(s => new JsonObject
            {
                ["key"] = s.Key,
                ["name"] = s.DisplayName,
                ["type"] = s.Type,
                ["dir"] = s.Dir,
                ["port"] = p.PortOf(s),
                ["section"] = s.GroupName,
                ["enabled"] = p.IsEnabled(s),
            }).ToList();
            if (Output.Json)
            {
                Output.Write(new JsonArray(rows.Select(r => (JsonNode)r).ToArray()));
                return ExitCodes.Ok;
            }
            var key = p.Config.Services.Select(s => s.Key.Length).DefaultIfEmpty(0).Max();
            var name = p.Config.Services.Select(s => s.DisplayName.Length).DefaultIfEmpty(0).Max();
            foreach (var s in p.Config.Services)
                Output.Line($"{s.Key.PadRight(key)}  {s.DisplayName.PadRight(name)}  {s.Type,-8} {(p.PortOf(s) is { } port ? ":" + port : ""),-7} {Output.Dim(s.Dir)}"
                            + (s.GroupName.Length > 0 ? $"  {Output.Dim("[" + s.GroupName + "]")}" : "")
                            + (p.IsEnabled(s) ? "" : "  " + Output.Warn("disabled here")));
            if (p.Config.Services.Count == 0)
                Output.Line("No services yet. Add one with devrunner service add <key> --type <type>.");
            return ExitCodes.Ok;
        }

        private static int Show(CliArgs a)
        {
            a.Allow("service show");
            var p = ProjectRef.Load(a);
            var svc = Find(p, a.Need("a service"));
            a.NoMoreWords("service show");
            var node = (p.ReadConfigJson()["services"] as JsonArray)?.OfType<JsonObject>()
                .FirstOrDefault(o => string.Equals(o["key"].ReadString(), svc.Key, StringComparison.OrdinalIgnoreCase))?.DeepClone() ?? new JsonObject();
            var privateNames = p.GetEnv(svc.Key, EnvScope.Local).Keys.Order().ToList();
            var here = new JsonObject
            {
                ["enabled"] = p.IsEnabled(svc),
                ["port"] = p.PortOf(svc),
                ["privateEnv"] = new JsonArray(privateNames.Select(n => (JsonNode?)n).ToArray()),
            };
            if (Output.Json)
            {
                Output.Write(new JsonObject { ["config"] = node, ["thisMachine"] = here });
                return ExitCodes.Ok;
            }
            Output.Write(node);
            var notes = new List<string>();
            if (!p.IsEnabled(svc))
                notes.Add("disabled");
            if (p.PortOf(svc) != svc.DefaultPort)
                notes.Add($"port {p.PortOf(svc)}");
            if (privateNames.Count > 0)
                notes.Add("private variables " + string.Join(", ", privateNames));
            if (notes.Count > 0)
                Output.Line(Output.Dim("This machine: " + string.Join(" · ", notes)));
            return ExitCodes.Ok;
        }

        private static int Add(CliArgs a)
        {
            a.Allow("service add", [.. Fields, "type", "after", "before", "dry-run", "force"]);
            var key = a.Need("the new service's key").Trim();
            a.NoMoreWords("service add");
            var type = CheckType(a.Value("type") ?? throw new RemoteError(ExitCodes.Usage, $"--type is needed: {string.Join(", ", Project.ServiceTypes)}."));
            var p = ProjectRef.Load(a);
            if (p.Service(key) != null)
                throw new RemoteError(ExitCodes.Refused, $"There's already a service '{key}'.");
            return Edits.Apply(a, p, $"Added {key}.", project =>
            {
                var def = project.ReadDefinition();
                var svc = new ServiceDefinition { Key = key, Name = key, Type = type };
                ApplyFields(a, svc);
                def.Services.Insert(Position(a, project, def) ?? def.Services.Count, svc);
                project.SaveDefinition(def);
                AfterSave(a, project, key, svc.Group);
            });
        }

        private static int Set(CliArgs a)
        {
            a.Allow("service set", [.. Fields, "type", "unset", "dry-run", "force"]);
            var p = ProjectRef.Load(a);
            var key = Find(p, a.Need("a service")).Key;
            a.NoMoreWords("service set");
            if (!Fields.Append("type").Append("unset").Any(a.Has))
                throw new RemoteError(ExitCodes.Usage, "Nothing to change. Run devrunner service --help for the fields.");
            var unset = a.Values("unset").Select(u => u.ToLowerInvariant()).ToList();
            if (unset.FirstOrDefault(u => !Unsettable.Contains(u)) is { } bad)
                throw new RemoteError(ExitCodes.Usage, $"--unset can't clear '{bad}'. It can clear: {string.Join(", ", Unsettable)}.");
            return Edits.Apply(a, p, $"Changed {key}.", project =>
            {
                var def = project.ReadDefinition();
                var svc = def.Services.First(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (a.Value("type") is { } type)
                    svc.Type = CheckType(type);
                ApplyFields(a, svc);
                foreach (var u in unset)
                    Clear(svc, u);
                project.SaveDefinition(def);
                if (unset.Contains("env"))
                    project.SetEnv(key, EnvScope.Shared, []);
                AfterSave(a, project, key, svc.Group);
            });
        }

        private static int Rename(CliArgs a)
        {
            a.Allow("service rename", "name", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var svc = Find(p, a.Need("a service"));
            var newKey = a.Next()?.Trim();
            var newName = a.Value("name")?.Trim();
            a.NoMoreWords("service rename");
            if (string.IsNullOrEmpty(newKey) && string.IsNullOrEmpty(newName))
                throw new RemoteError(ExitCodes.Usage, "Give the new key, or --name for the name it shows.");
            if (!string.IsNullOrEmpty(newKey))
            {
                if (p.Service(newKey) is { } taken && taken != svc)
                    throw new RemoteError(ExitCodes.Refused, $"There's already a service '{newKey}'.");
                if (IsRunning(p, svc.Key))
                    throw new RemoteError(ExitCodes.Refused, $"{svc.Key} is running. Stop it first: devrunner stop {svc.Key}");
            }
            return Edits.Apply(a, p, $"Renamed {svc.Key}" + (string.IsNullOrEmpty(newKey) ? $": it shows as {newName}." : $" to {newKey}."), project =>
            {
                var def = project.ReadDefinition();
                var s = def.Services.First(x => x.Key.Equals(svc.Key, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(newKey))
                {
                    if (s.Name == s.Key && string.IsNullOrEmpty(newName))
                        s.Name = newKey;
                    s.Key = newKey;
                }
                if (!string.IsNullOrEmpty(newName))
                    s.Name = newName;
                project.SaveDefinition(def);
            });
        }

        private static int Move(CliArgs a)
        {
            a.Allow("service move", "section", "before", "after", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var svc = Find(p, a.Need("a service"));
            a.NoMoreWords("service move");
            var section = a.Value("section");
            var anchorWord = a.Value("before") ?? a.Value("after");
            if (section == null && anchorWord == null)
                throw new RemoteError(ExitCodes.Usage, "Say where: --section <name>, --before <service> or --after <service>.");
            var anchor = anchorWord != null ? Find(p, anchorWord) : null;
            var group = section != null ? (section.Equals(Targets.OtherSection, StringComparison.OrdinalIgnoreCase) ? "" : Sections.Existing(p, section) ?? section.Trim())
                : anchor!.GroupName;
            return Edits.Apply(a, p, $"Moved {svc.Key}" + (group.Length > 0 ? $" to {group}." : " to Other."), project =>
            {
                var layout = project.Config.Services.Where(s => s.Key != svc.Key).Select(s => (s.Key, Group: s.GroupName)).ToList();
                int at;
                if (anchor != null)
                {
                    at = layout.FindIndex(x => x.Key == anchor.Key);
                    if (a.Has("after"))
                        at++;
                }
                else
                {
                    var last = layout.FindLastIndex(x => x.Group.Equals(group, StringComparison.OrdinalIgnoreCase));
                    at = last >= 0 ? last + 1 : layout.Count;
                }
                layout.Insert(at, (svc.Key, group));
                var names = project.SectionNames();
                if (group.Length > 0 && !names.Contains(group, StringComparer.OrdinalIgnoreCase))
                    names.Add(group);
                project.SaveLayout(names, layout);
            });
        }

        private static int Remove(CliArgs a)
        {
            a.Allow("service remove", "yes", "dry-run", "force");
            var p = ProjectRef.Load(a);
            var svc = Find(p, a.Need("a service"));
            a.NoMoreWords("service remove");
            Edits.CheckComments(a, p);
            if (!a.Has("dry-run"))
            {
                Output.Confirm(a, $"Remove {svc.DisplayName} ({svc.Key}) from {Path.GetFileName(p.ConfigPath)}?");
                if (IsRunning(p, svc.Key))
                {
                    var stop = ProjectRef.Request("run", p.ConfigPath, [svc.Key]);
                    stop["action"] = "stop";
                    AppLink.Send(stop);
                }
            }
            return Edits.Apply(a, p, $"Removed {svc.Key}.", project => project.RemoveService(svc.Key));
        }

        public static ServiceConfig Find(Project p, string word)
        {
            return p.Config.Services.FirstOrDefault(s => s.Key.Equals(word, StringComparison.OrdinalIgnoreCase))
                   ?? p.Config.Services.FirstOrDefault(s => s.DisplayName.Equals(word, StringComparison.OrdinalIgnoreCase))
                   ?? throw new RemoteError(ExitCodes.NotFound, $"No service '{word}'. Services: {string.Join(", ", p.Config.Services.Select(s => s.Key))}.");
        }

        private static bool IsRunning(Project p, string key)
        {
            try
            {
                var reply = AppLink.TrySend(ProjectRef.Request("status", p.ConfigPath, [key]));
                return reply != null && Everyday.ServiceList(reply).Any(Everyday.IsActive);
            }
            catch (RemoteError e) when (e.Code == ExitCodes.NotFound)
            {
                return false;
            }
        }

        private static string CheckType(string type)
        {
            var t = type.Trim().ToLowerInvariant();
            return Project.ServiceTypes.Contains(t) ? t
                : throw new RemoteError(ExitCodes.Usage, $"'{type}' isn't a type. Types: {string.Join(", ", Project.ServiceTypes)}.");
        }

        private static int? Position(CliArgs a, Project p, ProjectDefinition def)
        {
            var word = a.Value("before") ?? a.Value("after");
            if (word == null)
                return null;
            var anchor = Find(p, word);
            var at = def.Services.FindIndex(s => s.Key.Equals(anchor.Key, StringComparison.OrdinalIgnoreCase));
            return a.Has("after") ? at + 1 : at;
        }

        private static void ApplyFields(CliArgs a, ServiceDefinition s)
        {
            if (a.Value("name") is { } name)
                s.Name = name;
            if (a.Value("dir") is { } dir)
                s.Dir = dir;
            if (a.Has("port"))
                s.Port = Port(a, "port");
            if (a.Value("url") is { } url)
                s.Url = url;
            if (a.Value("section") is { } section)
                s.Group = section.Equals(Targets.OtherSection, StringComparison.OrdinalIgnoreCase) ? null : section;
            if (a.Value("color") is { } color)
                s.Color = Project.Colors.Contains(color.ToLowerInvariant()) ? color.ToLowerInvariant()
                    : throw new RemoteError(ExitCodes.Usage, $"'{color}' isn't a colour. Colours: {string.Join(", ", Project.Colors)}.");
            if (a.Value("script") is { } script)
                s.Script = script;
            if (a.Value("cmd") is { } cmd)
                s.Cmd = cmd;
            if (a.Has("arg"))
                s.Args = CommandArgs.Join(a.Values("arg"));
            if (a.Value("health") is { } health)
                (s.Health, s.HealthValue) = Health(health);
            if (a.Value("image") is { } image)
                s.Image = image;
            if (a.Has("container-port"))
                s.ContainerPort = Port(a, "container-port");
            if (a.Has("docker-arg"))
                s.DockerArgs = CommandArgs.Join(a.Values("docker-arg"));
            if (a.Value("compose-file") is { } file)
                s.ComposeFile = file;
            if (a.Value("compose-service") is { } composeService)
                s.ComposeService = composeService;
            if (a.Has("disabled"))
                s.Enabled = false;
            if (a.Has("enabled"))
                s.Enabled = true;
        }

        private static void Clear(ServiceDefinition s, string field)
        {
            switch (field)
            {
                case "name": s.Name = s.Key; break;
                case "url": s.Url = null; break;
                case "port": s.Port = null; break;
                case "color": s.Color = null; break;
                case "section": s.Group = null; break;
                case "script": s.Script = null; break;
                case "cmd": s.Cmd = null; break;
                case "arg": s.Args = null; break;
                case "health": (s.Health, s.HealthValue) = ("auto", null); break;
                case "image": s.Image = null; break;
                case "container-port": s.ContainerPort = null; break;
                case "docker-arg": s.DockerArgs = null; break;
                case "compose-file": s.ComposeFile = null; break;
                case "compose-service": s.ComposeService = null; break;
            }
        }

        // New variables, and a new section added to the "sections" list when the project keeps one.
        private static void AfterSave(CliArgs a, Project project, string key, string? group)
        {
            if (a.Values("env").Count > 0)
            {
                var env = project.GetEnv(key, EnvScope.Shared);
                foreach (var (k, v) in Env.Pairs(a.Values("env")))
                    env[k] = v;
                project.SetEnv(key, EnvScope.Shared, env);
            }
            if (project.Config.Sections != null && !string.IsNullOrWhiteSpace(group) && !project.Config.Sections.Contains(group.Trim(), StringComparer.OrdinalIgnoreCase))
                project.SaveLayout([.. project.SectionNames()], project.Config.Services.Select(s => (s.Key, s.GroupName)).ToList());
        }

        public static int? Port(CliArgs a, string option)
        {
            var port = a.Int(option);
            return port is >= 1 and <= 65535 ? port : throw new RemoteError(ExitCodes.Usage, $"--{option} must be 1–65535.");
        }

        // auto, none, port, http, http:/path, log:<pattern>
        private static (string Kind, string? Value) Health(string text)
        {
            var colon = text.IndexOf(':');
            var kind = (colon < 0 ? text : text[..colon]).Trim().ToLowerInvariant();
            var value = colon < 0 ? null : text[(colon + 1)..].Trim();
            if (kind is not ("auto" or "none" or "port" or "http" or "log"))
                throw new RemoteError(ExitCodes.Usage, "--health takes auto, none, port, http, http:/path or log:<pattern>.");
            if (kind == "log" && string.IsNullOrEmpty(value))
                throw new RemoteError(ExitCodes.Usage, "--health log needs the pattern: log:<pattern>.");
            return (kind, string.IsNullOrEmpty(value) ? null : value);
        }
    }
}
