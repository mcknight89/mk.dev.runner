using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    // Which project a command is about: --project (a name, folder or file), or the nearest config from the current folder up.
    internal static class ProjectRef
    {
        // A config file path, or a project name for the app to look up.
        public static string Resolve(CliArgs a)
        {
            var given = a.Value("project");
            if (given != null)
                return Directory.Exists(given) || File.Exists(given) ? ConfigIn(Path.GetFullPath(given)) : given;
            var dir = PathHelper.FindUp(Environment.CurrentDirectory, d => Project.FindConfigs(d.FullName).Count > 0)
                      ?? throw new RemoteError(ExitCodes.NotFound, $"No {Project.FolderConfigName} here or in any folder above. Create one with devrunner init, or pick a project with --project <name>.");
            return ConfigIn(dir);
        }

        // The project's config file, asking the app when --project is a name.
        public static string ConfigPath(CliArgs a)
        {
            var found = Resolve(a);
            if (File.Exists(found))
                return found;
            var projects = AppLink.Send(new JsonObject { ["cmd"] = "projects" })["projects"] as JsonArray ?? [];
            var match = projects.FirstOrDefault(p => string.Equals(p?["name"].ReadString(), found, StringComparison.OrdinalIgnoreCase));
            return match?["config"].ReadString()
                   ?? throw new RemoteError(ExitCodes.NotFound, $"No project called '{found}'. Projects: {string.Join(", ", projects.Select(p => p?["name"].ReadString()))}.");
        }

        public static Project Load(CliArgs a)
        {
            return Project.Load(ConfigPath(a));
        }

        public static string ConfigIn(string path)
        {
            if (File.Exists(path))
                return path;
            var configs = Project.FindConfigs(path);
            if (configs.Count == 0)
                throw new RemoteError(ExitCodes.NotFound, $"No {Project.FolderConfigName} in {path}. Create one with devrunner init.");
            if (configs.Count > 1 && !Path.GetFileName(configs[0]).Equals(Project.FolderConfigName, StringComparison.OrdinalIgnoreCase))
                throw new RemoteError(ExitCodes.Usage, $"{path} has more than one config ({string.Join(", ", configs.Select(Path.GetFileName))}). Pick one with --project <file>.");
            return configs[0];
        }

        // a request about this project, with the command's targets
        public static JsonObject Request(string command, CliArgs a)
        {
            return Request(command, Resolve(a), a.Words, a.Values("section"));
        }

        public static JsonObject Request(string command, string project, IEnumerable<string> targets, IEnumerable<string>? sections = null)
        {
            return new JsonObject
            {
                ["cmd"] = command,
                ["project"] = project,
                ["targets"] = new JsonArray(targets.Select(w => (JsonNode?)w).ToArray()),
                ["sections"] = new JsonArray((sections ?? []).Select(w => (JsonNode?)w).ToArray()),
            };
        }

        // sends it (starting Dev Runner if needed) and says when the project was added to it
        public static JsonObject Send(JsonObject request)
        {
            var reply = AppLink.Send(request);
            if (reply["added"].ReadBool() == true)
                Output.Note($"Added {request["project"]} to Dev Runner.");
            return reply;
        }
    }
}
