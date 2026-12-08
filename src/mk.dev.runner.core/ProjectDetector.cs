using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using mk.dev.runner.core.Config;
using mk.dev.runner.core.Runtime;
using mk.helpers;

namespace mk.dev.runner.core
{
    // Builds a first .dev.json for a folder: .NET web and worker projects, package.json dev/start scripts,
    // and the services in a compose file.
    public static partial class ProjectDetector
    {
        private const int MaxDepth = 4;
        private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", "dist", "build", "out", "packages", "wwwroot" };

        public static JsonObject Detect(string root)
        {
            root = Path.GetFullPath(root);
            var services = new JsonArray();
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in Folders(root, 0))
            {
                foreach (var csproj in Directory.GetFiles(dir, "*.csproj").Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (Dotnet(root, csproj, keys) is { } svc)
                        services.Add(svc);
                }
                if (Npm(root, dir, keys) is { } npm)
                    services.Add(npm);
                if (Docker.FindComposeFile(dir, null) is { } compose)
                {
                    foreach (var name in ComposeServices(File.ReadAllLines(compose)))
                        services.Add(new JsonObject { ["key"] = UniqueKey(name, keys), ["name"] = name, ["type"] = "compose", ["dir"] = Relative(root, dir), ["composeService"] = name });
                }
            }
            var globals = new JsonObject { ["dotnetMode"] = "watch" };
            var solution = Directory.GetFiles(root, "*.sln").Concat(Directory.GetFiles(root, "*.slnx")).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (solution != null)
                globals["solution"] = Path.GetFileName(solution);
            return new JsonObject { ["globals"] = globals, ["services"] = services };
        }

        private static IEnumerable<string> Folders(string dir, int depth)
        {
            yield return dir;
            if (depth >= MaxDepth)
                yield break;
            string[] subs;
            try
            {
                subs = Directory.GetDirectories(dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                yield break;
            }
            foreach (var sub in subs.Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(sub);
                if (name.StartsWith('.') || SkipDirs.Contains(name))
                    continue;
                foreach (var d in Folders(sub, depth + 1))
                    yield return d;
            }
        }

        private static JsonObject? Dotnet(string root, string csproj, HashSet<string> keys)
        {
            var text = File.ReadAllText(csproj);
            if (!text.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase) && !text.Contains("Microsoft.NET.Sdk.Worker", StringComparison.OrdinalIgnoreCase))
                return null;
            var name = Path.GetFileNameWithoutExtension(csproj);
            var dir = Path.GetDirectoryName(csproj)!;
            var svc = new JsonObject
            {
                ["key"] = UniqueKey(name, keys),
                ["name"] = name,
                ["type"] = "dotnet",
                ["dir"] = Relative(root, dir),
            };
            if (LaunchPort(dir) is int port)
                svc["defaultPort"] = port;
            return svc;
        }

        // The port in Properties/launchSettings.json, preferring an http address.
        private static int? LaunchPort(string projectDir)
        {
            var path = Path.Combine(projectDir, "Properties", "launchSettings.json");
            if (!File.Exists(path))
                return null;
            JsonObject settings;
            try
            {
                settings = File.ReadAllText(path).ParseJsonObject();
            }
            catch (JsonException)
            {
                return null;
            }
            var urls = (settings["profiles"] as JsonObject ?? [])
                .Select(p => p.Value?["applicationUrl"].ReadString())
                .OfType<string>()
                .SelectMany(u => u.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .ToList();
            var best = urls.FirstOrDefault(u => u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? urls.FirstOrDefault();
            return best != null && Uri.TryCreate(best, UriKind.Absolute, out var uri) && uri.Port > 0 ? uri.Port : null;
        }

        private static JsonObject? Npm(string root, string dir, HashSet<string> keys)
        {
            var path = Path.Combine(dir, "package.json");
            if (!File.Exists(path))
                return null;
            JsonObject package;
            try
            {
                package = File.ReadAllText(path).ParseJsonObject();
            }
            catch (JsonException)
            {
                return null;
            }
            var scripts = package["scripts"] as JsonObject;
            var script = scripts?["dev"] != null ? "dev" : scripts?["start"] != null ? "start" : null;
            if (script == null)
                return null;
            var name = package["name"].ReadString() ?? Path.GetFileName(dir);
            var svc = new JsonObject
            {
                ["key"] = UniqueKey(name, keys),
                ["name"] = name,
                ["type"] = "npm",
                ["dir"] = Relative(root, dir),
            };
            if (script != "dev")
                svc["script"] = script;
            return svc;
        }

        // Service names under the top-level "services:" of a compose file. Read line by line; no YAML parser needed.
        public static List<string> ComposeServices(IEnumerable<string> lines)
        {
            var names = new List<string>();
            var inServices = false;
            int? indent = null;
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd();
                if (line.Length == 0 || line.TrimStart().StartsWith('#'))
                    continue;
                var lead = line.Length - line.TrimStart().Length;
                if (lead == 0)
                {
                    inServices = line == "services:";
                    indent = null;
                    continue;
                }
                if (!inServices)
                    continue;
                indent ??= lead;
                if (lead == indent && ServiceLine().Match(line.Trim()) is { Success: true } m)
                    names.Add(m.Groups[1].Value);
            }
            return names;
        }

        private static string UniqueKey(string name, HashSet<string> keys)
        {
            var key = name.Replace('.', '-').ToSlug();
            if (key.Length == 0)
                key = "service";
            var candidate = key;
            for (var i = 2; !keys.Add(candidate); i++)
                candidate = $"{key}-{i}";
            return candidate;
        }

        private static string Relative(string root, string dir)
        {
            var rel = Path.GetRelativePath(root, dir);
            return rel == "." ? "." : PathHelper.ToForwardSlashes(rel);
        }

        [GeneratedRegex(@"^[""']?([A-Za-z0-9._-]+)[""']?:$")]
        private static partial Regex ServiceLine();
    }
}
