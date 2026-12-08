using System.Text.Json.Nodes;
using mk.dev.runner.core;
using mk.dev.runner.core.Config;
using mk.dev.runner.core.Remote;
using mk.helpers;

namespace mk.dev.runner.cli
{
    internal static class Init
    {
        public static int Run(CliArgs a)
        {
            a.Allow("init", "name", "dry-run", "force");
            var dir = Path.GetFullPath(a.Next() ?? Environment.CurrentDirectory);
            a.NoMoreWords("init");
            if (!Directory.Exists(dir))
                throw new RemoteError(ExitCodes.NotFound, $"No folder {dir}.");
            var path = Path.Combine(dir, Project.FolderConfigName);
            if (File.Exists(path) && !a.Has("force") && !a.Has("dry-run"))
                throw new RemoteError(ExitCodes.Refused, $"{path} already exists. Add --force to replace it (the old one is kept as a .bak file).");

            var config = ProjectDetector.Detect(dir);
            if (a.Value("name") is { } name)
                config.Insert(0, "name", name);
            var services = (config["services"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (a.Has("dry-run"))
            {
                Output.Write(config);
                return ExitCodes.Ok;
            }

            if (File.Exists(path))
            {
                var backup = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bak";
                File.Copy(path, backup);
                Output.Note($"Kept the old file as {Path.GetFileName(backup)}.");
            }
            Json.WriteObject(path, config);

            var added = Add(path);
            if (Output.Json)
            {
                Output.Write(new JsonObject { ["config"] = path, ["services"] = services.Count, ["added"] = added });
                return ExitCodes.Ok;
            }
            Output.Line($"Wrote {path} with {services.Count} service{(services.Count == 1 ? "" : "s")}.");
            foreach (var s in services)
            {
                var port = s["defaultPort"].ReadInt() is int n ? $" :{n}" : "";
                Output.Line($"  {s["key"].ReadString()}  {Output.Dim(s["type"].ReadString() + " in " + (s["dir"].ReadString() ?? "."))}{port}");
            }
            if (services.Count == 0)
                Output.Line("Nothing found to run. Add services with devrunner service add.");
            if (added)
                Output.Line("Added it to Dev Runner. Start it with devrunner start.");
            return ExitCodes.Ok;
        }

        private static bool Add(string path)
        {
            try
            {
                AppLink.Send(new JsonObject { ["cmd"] = "project-add", ["path"] = path });
                return true;
            }
            catch (RemoteError e) when (e.Code == ExitCodes.NoApp)
            {
                Output.Note($"Couldn't add it to Dev Runner: {e.Message}");
                return false;
            }
        }
    }
}
