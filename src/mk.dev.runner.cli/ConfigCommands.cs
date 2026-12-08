using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // config show|get|set|unset|check|path: any value in .dev.json by its path, e.g. globals.dotnetMode or services.api.defaultPort
    internal static class ConfigCommands
    {
        public static readonly string[] Subs = ["show", "get", "set", "unset", "check", "path"];

        public static int Run(CliArgs a)
        {
            return Commands.Sub(a, "config", Subs) switch
            {
                "show" => Show(a),
                "get" => Get(a),
                "set" => Set(a),
                "unset" => Unset(a),
                "check" => Check(a),
                _ => PathOf(a),
            };
        }

        private static int PathOf(CliArgs a)
        {
            a.Allow("config path");
            a.NoMoreWords("config path");
            Output.Line(ProjectRef.ConfigPath(a));
            return ExitCodes.Ok;
        }

        private static int Show(CliArgs a)
        {
            a.Allow("config show");
            a.NoMoreWords("config show");
            var path = ProjectRef.ConfigPath(a);
            if (Output.Json)
                Output.Write(File.ReadAllText(path).ParseJsonObject());
            else
                Console.Out.Write(File.ReadAllText(path));
            var problems = Problems(path, out _);
            Output.Note(problems.Count == 0 ? Output.Dim("Valid.") : Output.Bad("Problems:\n  " + string.Join("\n  ", problems)));
            return problems.Count == 0 ? ExitCodes.Ok : ExitCodes.Refused;
        }

        private static int Check(CliArgs a)
        {
            a.Allow("config check");
            a.NoMoreWords("config check");
            var path = ProjectRef.ConfigPath(a);
            var problems = Problems(path, out var project);
            if (Output.Json)
                Output.Write(new JsonObject { ["valid"] = problems.Count == 0, ["problems"] = new JsonArray(problems.Select(p => (JsonNode?)p).ToArray()) });
            else if (problems.Count == 0)
            {
                var services = project!.Config.Services.Count;
                var sections = project.SectionNames().Count;
                Output.Line($"{Output.Good("✓")} {Path.GetFileName(path)} is valid: {services} service{(services == 1 ? "" : "s")}, {sections} section{(sections == 1 ? "" : "s")}.");
            }
            else
            {
                foreach (var p in problems)
                    Output.Line($"{Output.Bad("✗")} {p}");
            }
            return problems.Count == 0 ? ExitCodes.Ok : ExitCodes.Refused;
        }

        public static List<string> Problems(string path, out Project? project)
        {
            project = null;
            try
            {
                project = Project.Load(path);
                var problems = Project.Validate(project.ReadDefinition());
                problems.AddRange(project.Config.Services.Where(s => !Project.ServiceTypes.Contains(s.Type))
                    .Select(s => $"{s.Key}: '{s.Type}' isn't a type ({string.Join(", ", Project.ServiceTypes)})."));
                return problems;
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or IOException)
            {
                return [e.Message];
            }
        }

        private static int Get(CliArgs a)
        {
            a.Allow("config get");
            var path = a.Need("a path, e.g. globals.dotnetMode");
            a.NoMoreWords("config get");
            var node = Find(ProjectRef.Load(a).ReadConfigJson(), path, create: false, out _, out _)
                       ?? throw new RemoteError(ExitCodes.NotFound, $"Nothing at {path}.");
            if (!Output.Json && node is JsonValue v && v.TryGetValue<string>(out var text))
                Output.Line(text);
            else
                Output.Write(node);
            return ExitCodes.Ok;
        }

        private static int Set(CliArgs a)
        {
            a.Allow("config set", "dry-run", "force");
            var path = a.Need("a path, e.g. globals.dotnetMode");
            var value = Value(a.Need("the value"));
            a.NoMoreWords("config set");
            var p = ProjectRef.Load(a);
            return Edits.Apply(a, p, $"Set {path}.", project =>
            {
                var raw = project.ReadConfigJson();
                Find(raw, path, create: true, out var parent, out var name);
                if (parent is JsonObject o)
                    o[name] = value?.DeepClone();
                else if (parent is JsonArray arr)
                    arr[int.Parse(name, CultureInfo.InvariantCulture)] = value?.DeepClone();
                project.SaveConfigJson(raw);
            });
        }

        private static int Unset(CliArgs a)
        {
            a.Allow("config unset", "dry-run", "force");
            var path = a.Need("a path, e.g. globals.solution");
            a.NoMoreWords("config unset");
            var p = ProjectRef.Load(a);
            if (Find(p.ReadConfigJson(), path, create: false, out _, out _) == null)
                throw new RemoteError(ExitCodes.NotFound, $"Nothing at {path}.");
            return Edits.Apply(a, p, $"Removed {path}.", project =>
            {
                var raw = project.ReadConfigJson();
                Find(raw, path, create: false, out var parent, out var name);
                if (parent is JsonObject o)
                    o.Remove(name);
                else if (parent is JsonArray arr)
                    arr.RemoveAt(int.Parse(name, CultureInfo.InvariantCulture));
                project.SaveConfigJson(raw);
            });
        }

        // Walks a dotted path. In a list, a part is a position or, for services, a service key.
        private static JsonNode? Find(JsonObject root, string path, bool create, out JsonNode parent, out string name)
        {
            var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
                throw new RemoteError(ExitCodes.Usage, "Give a path, e.g. globals.dotnetMode.");
            JsonNode node = root;
            for (var i = 0; ; i++)
            {
                var part = parts[i];
                var last = i == parts.Length - 1;
                JsonNode? next;
                if (node is JsonArray arr)
                {
                    var at = IndexIn(arr, part);
                    if (at < 0 || at >= arr.Count)
                        throw new RemoteError(ExitCodes.NotFound, $"Nothing called '{part}' in {string.Join(".", parts[..i])}.");
                    part = at.ToString(CultureInfo.InvariantCulture);
                    next = arr[at];
                }
                else if (node is JsonObject obj)
                {
                    next = obj[part];
                    if (next == null && create && !last)
                        obj[part] = next = new JsonObject();
                }
                else
                    throw new RemoteError(ExitCodes.Usage, $"{string.Join(".", parts[..i])} is a value, not a list or object.");
                if (last)
                {
                    parent = node;
                    name = part;
                    return next;
                }
                if (next == null)
                {
                    parent = node;
                    name = part;
                    return null;
                }
                node = next;
            }
        }

        private static int IndexIn(JsonArray arr, string part)
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                return n;
            for (var i = 0; i < arr.Count; i++)
            {
                if (arr[i] is JsonObject o && string.Equals(o["key"].ReadString(), part, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        // true, false, null, numbers and JSON are read as such; anything else is text.
        private static JsonNode? Value(string text)
        {
            var t = text.Trim();
            if (t is "true" or "false" or "null" || t.StartsWith('{') || t.StartsWith('[') || t.StartsWith('"')
                || double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                try
                {
                    return JsonNode.Parse(t);
                }
                catch (JsonException e)
                {
                    throw new RemoteError(ExitCodes.Usage, $"'{text}' isn't valid JSON: {e.Message}");
                }
            }
            return JsonValue.Create(text);
        }
    }
}
